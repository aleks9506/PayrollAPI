using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Countries;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface IStatutoryConfigurationService
{
    Task<StatutoryConfigurationDto> GetAsync(Guid companyId, CancellationToken ct);
    Task<StatutoryReadinessDto> GetReadinessAsync(Guid companyId, DateOnly? asOf, CancellationToken ct);
    Task<StatutoryConfigurationDto> EnableAsync(Guid companyId, EnableStatutoryPayrollRequest request, CancellationToken ct);
    Task<StatutoryConfigurationDto> DisableAsync(Guid companyId, CancellationToken ct);
    Task<PagedResult<ContributionBaseClassificationDto>> ListClassificationsAsync(Guid companyId, Guid? itemDefinitionId, PageRequest page, CancellationToken ct);
    Task<ContributionBaseClassificationDto> CreateClassificationAsync(Guid companyId, ContributionBaseClassificationRequest request, CancellationToken ct);
    Task DeactivateClassificationAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class StatutoryConfigurationService(
    ICompanyAccessService access,
    ICompanyRepository companies,
    IStatutoryConfigurationRepository statutory,
    IPayrollItemDefinitionRepository definitions,
    IStatutoryReadinessService readiness,
    IPayrollCalculatorResolver resolver,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IStatutoryConfigurationService
{
    public async Task<StatutoryConfigurationDto> GetAsync(Guid companyId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        var company = await GetCompanyAsync(companyId, ct);
        return ToDto(company.CountryCode, await statutory.GetAsync(companyId, company.CountryCode, ct));
    }

    public async Task<StatutoryReadinessDto> GetReadinessAsync(Guid companyId, DateOnly? asOf, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var company = await GetCompanyAsync(companyId, ct);
        return await readiness.EvaluateAsync(company, asOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), ct);
    }

    public async Task<StatutoryConfigurationDto> EnableAsync(Guid companyId, EnableStatutoryPayrollRequest request, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var company = await GetCompanyAsync(companyId, ct);

        var check = await readiness.EvaluateAsync(company, request.EffectiveFrom, ct);
        if (!check.IsReady)
        {
            throw new MissingConfigurationException(
                $"Statutory payroll cannot be enabled for {company.CountryCode} yet: {string.Join(" ", check.Issues)}");
        }

        var configuration = await statutory.GetAsync(companyId, company.CountryCode, ct);
        if (configuration is null)
        {
            configuration = new CompanyStatutoryConfiguration { CompanyId = companyId, CountryCode = company.CountryCode };
            await statutory.AddAsync(configuration, ct);
        }

        configuration.Enable(membership.UserId, request.EffectiveFrom, clock.GetUtcNow().UtcDateTime);
        await audit.RecordAsync(companyId, "StatutoryPayroll.Enabled", nameof(CompanyStatutoryConfiguration), configuration.Id,
            new { company.CountryCode, request.EffectiveFrom }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(company.CountryCode, configuration);
    }

    public async Task<StatutoryConfigurationDto> DisableAsync(Guid companyId, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var company = await GetCompanyAsync(companyId, ct);
        var configuration = await statutory.GetAsync(companyId, company.CountryCode, ct)
            ?? throw new NotFoundException("StatutoryConfiguration", companyId);

        configuration.Disable(membership.UserId, clock.GetUtcNow().UtcDateTime);
        await audit.RecordAsync(companyId, "StatutoryPayroll.Disabled", nameof(CompanyStatutoryConfiguration), configuration.Id,
            new { company.CountryCode }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(company.CountryCode, configuration);
    }

    public async Task<PagedResult<ContributionBaseClassificationDto>> ListClassificationsAsync(
        Guid companyId, Guid? itemDefinitionId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        var company = await GetCompanyAsync(companyId, ct);
        return (await statutory.ListClassificationsAsync(companyId, company.CountryCode, itemDefinitionId, page, ct)).Map(ToDto);
    }

    public async Task<ContributionBaseClassificationDto> CreateClassificationAsync(
        Guid companyId, ContributionBaseClassificationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var company = await GetCompanyAsync(companyId, ct);

        if (request.EffectiveTo is not null && request.EffectiveTo < request.EffectiveFrom)
        {
            throw new RequestValidationException(nameof(request.EffectiveTo), "EffectiveTo cannot precede EffectiveFrom.");
        }

        var item = await definitions.GetByIdAsync(companyId, request.ItemDefinitionId, ct)
            ?? throw new RequestValidationException(nameof(request.ItemDefinitionId), "The pay item does not exist in this company.");
        if (item.Category != PayrollItemCategory.Earning)
        {
            throw new RequestValidationException(nameof(request.ItemDefinitionId), "Only earning pay items are classified against contribution bases.");
        }

        var categories = resolver.Resolve(company.CountryCode).Profile.ContributionBaseCategories;
        var category = request.BaseCategory.Trim();
        if (!categories.Contains(category))
        {
            throw new RequestValidationException(nameof(request.BaseCategory),
                $"Unknown contribution-base category for {company.CountryCode}. Valid: {string.Join(", ", categories)}.");
        }

        if (await statutory.ClassificationOverlapsAsync(
                companyId, item.Id, company.CountryCode, category, request.EffectiveFrom, request.EffectiveTo, ct))
        {
            throw new ConflictException("An active classification for this item and category already overlaps the effective dates.");
        }

        var classification = new PayItemContributionBaseClassification
        {
            CompanyId = companyId,
            ItemDefinitionId = item.Id,
            CountryCode = company.CountryCode,
            BaseCategory = category,
            IsIncluded = request.IsIncluded,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = request.EffectiveTo,
            SourceReference = request.SourceReference.Trim()
        };

        await statutory.AddClassificationAsync(classification, ct);
        await audit.RecordAsync(companyId, "ContributionBaseClassification.Created", nameof(PayItemContributionBaseClassification), classification.Id,
            new { classification.ItemDefinitionId, classification.BaseCategory, classification.IsIncluded }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(classification);
    }

    public async Task DeactivateClassificationAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var classification = await statutory.GetClassificationAsync(companyId, id, ct)
            ?? throw new NotFoundException("ContributionBaseClassification", id);

        classification.Deactivate();
        await audit.RecordAsync(companyId, "ContributionBaseClassification.Deactivated", nameof(PayItemContributionBaseClassification), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Company> GetCompanyAsync(Guid companyId, CancellationToken ct) =>
        await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);

    private static StatutoryConfigurationDto ToDto(string countryCode, CompanyStatutoryConfiguration? c) =>
        c is null
            ? new(countryCode, false, null, null, null, null, null)
            : new(c.CountryCode, c.IsEnabled, c.EffectiveFrom, c.EnabledByUserId, c.EnabledAtUtc, c.DisabledByUserId, c.DisabledAtUtc);

    private static ContributionBaseClassificationDto ToDto(PayItemContributionBaseClassification c) =>
        new(c.Id, c.ItemDefinitionId, c.CountryCode, c.BaseCategory, c.IsIncluded, c.EffectiveFrom, c.EffectiveTo, c.SourceReference, c.IsActive);
}
