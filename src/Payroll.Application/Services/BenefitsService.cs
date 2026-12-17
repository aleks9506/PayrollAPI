using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public sealed class BenefitAccrualCalculator : IBenefitAccrualCalculator
{
    public decimal Calculate(BenefitCalculationInput input)
    {
        var basis = input.Base == BenefitCalculationBase.BaseSalary ? input.BaseSalary : input.GrossEarnings;
        var value = input.Method == BenefitCalculationMethod.PercentageOfBase
            ? basis * input.Rate / 100m
            : input.FixedAmount;
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

public interface IBenefitsService
{
    Task<PagedResult<BenefitItemDto>> ListItemsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<BenefitItemDto> CreateItemAsync(Guid companyId, BenefitItemRequest request, CancellationToken ct);
    Task<BenefitItemDto> UpdateItemAsync(Guid companyId, Guid id, BenefitItemRequest request, CancellationToken ct);
    Task DeactivateItemAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitItemDto> SetItemStatusAsync(Guid companyId, Guid id, bool isActive, CancellationToken ct);
    Task<PagedResult<BenefitConfigurationDto>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<BenefitConfigurationDto> CreateConfigurationAsync(Guid companyId, BenefitConfigurationRequest request, CancellationToken ct);
    Task<BenefitConfigurationDto> UpdateConfigurationAsync(Guid companyId, Guid id, BenefitConfigurationRequest request, CancellationToken ct);
    Task DeactivateConfigurationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<EmployeeBenefitAssociationDto>> ListAssociationsAsync(Guid companyId, Guid? employeeId, PageRequest page, CancellationToken ct);
    Task<EmployeeBenefitAssociationDto> CreateAssociationAsync(Guid companyId, EmployeeBenefitAssociationRequest request, CancellationToken ct);
    Task<EmployeeBenefitAssociationDto> UpdateAssociationAsync(Guid companyId, Guid id, EmployeeBenefitAssociationRequest request, CancellationToken ct);
    Task DeactivateAssociationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<ArlRiskClassDto>> ListRiskClassesAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<ArlRiskClassDto> CreateRiskClassAsync(Guid companyId, ArlRiskClassRequest request, CancellationToken ct);
    Task DeactivateRiskClassAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmployeeArlRiskClassDto> CreateEmployeeRiskClassAsync(Guid companyId, EmployeeArlRiskClassRequest request, CancellationToken ct);
    Task<PagedResult<EmployeeArlRiskClassDto>> ListEmployeeRiskClassesAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task DeactivateEmployeeRiskClassAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitsInitializationDto> InitializeDefaultsAsync(Guid companyId, CancellationToken ct);
}

public sealed record BenefitsInitializationDto(int BenefitItemsCreated, int ConfigurationsCreated, int EmployeeAssociationsCreated, int ArlRiskClassesCreated);

public static class ColombiaBenefitDefaults
{
    public const string Source = "https://www.vue.gov.co/tramites-y-consultas/orientacion-empleadores-liquidacion-aportes-al-sps";
    public const string DecretoReference = "https://www.serviciodeempleo.gov.co/normatividad/decreto-unico-del-sector-trabajo/";
    public static readonly (string Code, string Name, decimal Rate)[] ArlRiskClasses =
    [
        ("ARL_I", "ARL risk class I", 0.522m), ("ARL_II", "ARL risk class II", 1.044m),
        ("ARL_III", "ARL risk class III", 2.436m), ("ARL_IV", "ARL risk class IV", 4.350m),
        ("ARL_V", "ARL risk class V", 6.960m)
    ];
}

public sealed class BenefitsService(
    ICompanyAccessService access, IBenefitsRepository benefits, IEmployeeRepository employees,
    IPayrollItemDefinitionRepository definitions, IAllowanceService allowances, IAuditService audit, IUnitOfWork unitOfWork) : IBenefitsService
{
    public async Task<PagedResult<BenefitItemDto>> ListItemsAsync(Guid c, PageRequest p, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.Staff, ct); return (await benefits.ListItemsAsync(c, p, ct)).Map(ToDto); }
    public async Task<BenefitItemDto> CreateItemAsync(Guid c, BenefitItemRequest r, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct);
        var payrollItem = await definitions.GetByIdAsync(c, r.PayrollItemDefinitionId, ct) ?? throw new RequestValidationException(nameof(r.PayrollItemDefinitionId), "The payroll item does not exist in this company.");
        if (payrollItem.Category is not (PayrollItemCategory.EmployerContribution or PayrollItemCategory.StatutoryBenefit))
            throw new RequestValidationException(nameof(r.PayrollItemDefinitionId), "Benefits must use an employer contribution or statutory benefit payroll item.");
        var x = new BenefitItem { CompanyId = c, Code = r.Code.Trim().ToUpperInvariant(), Name = r.Name.Trim(), PayrollItemDefinitionId = r.PayrollItemDefinitionId };
        await benefits.AddItemAsync(x, ct); await audit.RecordAsync(c, "BenefitItem.Created", nameof(BenefitItem), x.Id, null, ct); await unitOfWork.SaveChangesAsync(ct);
        return new(x.Id, x.Code, x.Name, x.PayrollItemDefinitionId, x.IsActive);
    }
    public async Task<BenefitItemDto> UpdateItemAsync(Guid c, Guid id, BenefitItemRequest r, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetItemAsync(c, id, ct) ?? throw new NotFoundException("BenefitItem", id);
        var payrollItem = await definitions.GetByIdAsync(c, r.PayrollItemDefinitionId, ct) ?? throw new RequestValidationException(nameof(r.PayrollItemDefinitionId), "The payroll item does not exist in this company.");
        if (payrollItem.Category is not (PayrollItemCategory.EmployerContribution or PayrollItemCategory.StatutoryBenefit))
            throw new RequestValidationException(nameof(r.PayrollItemDefinitionId), "Benefits must use an employer contribution or statutory benefit payroll item.");
        x.Name = r.Name.Trim(); await audit.RecordAsync(c, "BenefitItem.Updated", nameof(BenefitItem), id, null, ct); await unitOfWork.SaveChangesAsync(ct);
        return new(x.Id, x.Code, x.Name, x.PayrollItemDefinitionId, x.IsActive);
    }
    public async Task DeactivateItemAsync(Guid c, Guid id, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetItemAsync(c, id, ct) ?? throw new NotFoundException("BenefitItem", id); x.Deactivate(); await unitOfWork.SaveChangesAsync(ct); }
    public async Task<BenefitItemDto> SetItemStatusAsync(Guid c, Guid id, bool isActive, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct);
        var x = await benefits.GetItemAsync(c, id, ct) ?? throw new NotFoundException("BenefitItem", id);
        if (isActive) x.Activate(); else x.Deactivate();
        await audit.RecordAsync(c, isActive ? "BenefitItem.Enabled" : "BenefitItem.Disabled", nameof(BenefitItem), id, new { isActive }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(x);
    }
    public async Task<PagedResult<BenefitConfigurationDto>> ListConfigurationsAsync(Guid c, PageRequest p, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.Staff, ct); return (await benefits.ListConfigurationsAsync(c, p, ct)).Map(ToDto); }
    public async Task<BenefitConfigurationDto> CreateConfigurationAsync(Guid c, BenefitConfigurationRequest r, CancellationToken ct) => await SaveConfigurationAsync(c, null, r, ct);
    public async Task<BenefitConfigurationDto> UpdateConfigurationAsync(Guid c, Guid id, BenefitConfigurationRequest r, CancellationToken ct) => await SaveConfigurationAsync(c, id, r, ct);
    public async Task DeactivateConfigurationAsync(Guid c, Guid id, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetConfigurationAsync(c, id, ct) ?? throw new NotFoundException("BenefitConfiguration", id); x.Deactivate(); await unitOfWork.SaveChangesAsync(ct); }
    public async Task<PagedResult<EmployeeBenefitAssociationDto>> ListAssociationsAsync(Guid c, Guid? e, PageRequest p, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.Staff, ct); return (await benefits.ListAssociationsAsync(c, e, p, ct)).Map(ToDto); }
    public async Task<EmployeeBenefitAssociationDto> CreateAssociationAsync(Guid c, EmployeeBenefitAssociationRequest r, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct);
        await ValidateAssociationAsync(c, r, ct);
        var x = new EmployeeBenefitAssociation { CompanyId = c };
        x.Update(r.EmployeeId, r.BenefitItemId, r.EffectiveFrom, r.EffectiveTo);
        await benefits.AddAssociationAsync(x, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(x);
    }

    public async Task<EmployeeBenefitAssociationDto> UpdateAssociationAsync(Guid c, Guid id, EmployeeBenefitAssociationRequest r, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct);
        var x = await benefits.GetAssociationAsync(c, id, ct)
            ?? throw new NotFoundException("EmployeeBenefitAssociation", id);
        await ValidateAssociationAsync(c, r, ct);
        x.Update(r.EmployeeId, r.BenefitItemId, r.EffectiveFrom, r.EffectiveTo);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(x);
    }

    public async Task DeactivateAssociationAsync(Guid c, Guid id, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetAssociationAsync(c, id, ct) ?? throw new NotFoundException("EmployeeBenefitAssociation", id); x.Deactivate(); await unitOfWork.SaveChangesAsync(ct); }
    public async Task<PagedResult<ArlRiskClassDto>> ListRiskClassesAsync(Guid c, PageRequest p, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.Staff, ct); return (await benefits.ListRiskClassesAsync(c, p, ct)).Map(ToDto); }
    public async Task<ArlRiskClassDto> CreateRiskClassAsync(Guid c, ArlRiskClassRequest r, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); _ = await benefits.GetItemAsync(c, r.BenefitItemId, ct) ?? throw new RequestValidationException(nameof(r.BenefitItemId), "The benefit item does not exist in this company."); var x = new ArlRiskClass { CompanyId = c, Code = r.Code.Trim().ToUpperInvariant(), Name = r.Name.Trim(), BenefitItemId = r.BenefitItemId, Rate = r.Rate, SourceReference = r.SourceReference.Trim() }; await benefits.AddRiskClassAsync(x, ct); await unitOfWork.SaveChangesAsync(ct); return new(x.Id, x.Code, x.Name, x.BenefitItemId, x.Rate, x.SourceReference, x.IsActive); }
    public async Task DeactivateRiskClassAsync(Guid c, Guid id, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetRiskClassAsync(c, id, ct) ?? throw new NotFoundException("ArlRiskClass", id); x.Deactivate(); await unitOfWork.SaveChangesAsync(ct); }
    public async Task<EmployeeArlRiskClassDto> CreateEmployeeRiskClassAsync(Guid c, EmployeeArlRiskClassRequest r, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); _ = await employees.GetByIdAsync(c, r.EmployeeId, ct) ?? throw new RequestValidationException(nameof(r.EmployeeId), "The employee does not exist in this company."); _ = await benefits.GetRiskClassAsync(c, r.ArlRiskClassId, ct) ?? throw new RequestValidationException(nameof(r.ArlRiskClassId), "The ARL risk class does not exist in this company."); ValidateDates(r.EffectiveFrom, r.EffectiveTo); if (await benefits.EmployeeRiskClassOverlapsAsync(c, r.EmployeeId, r.EffectiveFrom, r.EffectiveTo, null, ct)) throw new ConflictException("An active ARL risk-class association overlaps the effective dates."); var x = new EmployeeArlRiskClass { CompanyId = c, EmployeeId = r.EmployeeId, ArlRiskClassId = r.ArlRiskClassId, EffectiveFrom = r.EffectiveFrom, EffectiveTo = r.EffectiveTo }; await benefits.AddEmployeeRiskClassAsync(x, ct); await unitOfWork.SaveChangesAsync(ct); return new(x.Id, x.EmployeeId, x.ArlRiskClassId, x.EffectiveFrom, x.EffectiveTo, x.IsActive); }
    public async Task<PagedResult<EmployeeArlRiskClassDto>> ListEmployeeRiskClassesAsync(Guid c, PageRequest p, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.Staff, ct); return (await benefits.ListEmployeeRiskClassesAsync(c, p, ct)).Map(ToDto); }
    public async Task DeactivateEmployeeRiskClassAsync(Guid c, Guid id, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); var x = await benefits.GetEmployeeRiskClassAsync(c, id, ct) ?? throw new NotFoundException("EmployeeArlRiskClass", id); x.Deactivate(); await unitOfWork.SaveChangesAsync(ct); }
    public async Task<BenefitsInitializationDto> InitializeDefaultsAsync(Guid c, CancellationToken ct)
    {
        await access.RequireAsync(c, CompanyRoles.Administrators, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var createdItems = 0; var createdConfigurations = 0; var createdAssociations = 0; var createdRiskClasses = 0;
        var employeesInCompany = new List<Employee>();
        for (var page = 1; ; page++)
        {
            var result = await employees.ListAsync(c, new EmployeeFilter(null, null, null, EmploymentStatus.Active), new PageRequest(page, PageRequest.MaxPageSize), ct);
            employeesInCompany.AddRange(result.Items);
            if (employeesInCompany.Count >= result.TotalCount || result.Items.Count == 0) break;
        }

        var arlResult = await EnsureDefaultItemAsync(c, "ARL", "ARL employer contribution", PayrollItemCategory.EmployerContribution, ct);
        var ccfResult = await EnsureDefaultItemAsync(c, "CCF", "Caja de Compensación Familiar", PayrollItemCategory.EmployerContribution, ct);
        var interestResult = await EnsureDefaultItemAsync(c, "SEVERANCE_INTEREST", "Severance interest", PayrollItemCategory.StatutoryBenefit, ct);
        var serviceBonusResult = await EnsureDefaultItemAsync(c, "CO.PRIMA_SERVICIOS", "Service Bonus", PayrollItemCategory.StatutoryBenefit, ct);
        var arlItem = arlResult.Item; var ccfItem = ccfResult.Item; var interestItem = interestResult.Item; var serviceBonusItem = serviceBonusResult.Item;
        createdItems += arlResult.Created ? 1 : 0; createdItems += ccfResult.Created ? 1 : 0; createdItems += interestResult.Created ? 1 : 0; createdItems += serviceBonusResult.Created ? 1 : 0;
        createdConfigurations += await EnsureConfigurationAsync(c, ccfItem, 4m, today, ct);
        createdConfigurations += await EnsureConfigurationAsync(c, interestItem, 1m, today, ct, "User-supplied initial default; verify against Decreto 1072 de 2015: " + ColombiaBenefitDefaults.DecretoReference);
        createdConfigurations += await EnsureConfigurationAsync(c, serviceBonusItem, 100m / 12m, today, ct,
            "Monthly service bonus accrual: base salary / 12.", BenefitCalculationBase.BaseSalary);
        var existingRiskClasses = (await benefits.ListRiskClassesAsync(c, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items;
        foreach (var (code, name, rate) in ColombiaBenefitDefaults.ArlRiskClasses)
        {
            if (!existingRiskClasses.Any(x => x.Code == code))
            {
                await benefits.AddRiskClassAsync(new ArlRiskClass { CompanyId = c, Code = code, Name = name, BenefitItemId = arlItem.Id, Rate = rate, SourceReference = ColombiaBenefitDefaults.Source }, ct);
                createdRiskClasses++;
            }
        }
        foreach (var employee in employeesInCompany)
        {
            foreach (var item in new[] { ccfItem, interestItem, serviceBonusItem })
            {
                if (!await benefits.EmployeeBenefitAssociationExistsAsync(c, employee.Id, item.Id, today, ct))
                {
                    var association = new EmployeeBenefitAssociation { CompanyId = c };
                    association.Update(employee.Id, item.Id, today, null);
                    await benefits.AddAssociationAsync(association, ct);
                    createdAssociations++;
                }
            }
        }
        await audit.RecordAsync(c, "Benefits.DefaultsInitialized", nameof(BenefitItem), c,
            new { createdItems, createdConfigurations, createdAssociations, createdRiskClasses, source = ColombiaBenefitDefaults.Source }, ct);
        createdConfigurations += await allowances.InitializeDefaultsAsync(c, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new(createdItems, createdConfigurations, createdAssociations, createdRiskClasses);
    }
    private async Task<BenefitConfigurationDto> SaveConfigurationAsync(Guid c, Guid? id, BenefitConfigurationRequest r, CancellationToken ct) { await access.RequireAsync(c, CompanyRoles.PayrollOperations, ct); ValidateDates(r.EffectiveFrom, r.EffectiveTo); if (r.CalculationMethod == BenefitCalculationMethod.PercentageOfBase && r.Rate < 0) throw new RequestValidationException(nameof(r.Rate), "Rate cannot be negative."); var item = await benefits.GetItemAsync(c, r.BenefitItemId, ct) ?? throw new RequestValidationException(nameof(r.BenefitItemId), "The benefit item does not exist in this company."); if (await benefits.ConfigurationOverlapsAsync(c, item.Id, r.EffectiveFrom, r.EffectiveTo, id, ct)) throw new ConflictException("An active benefit configuration overlaps the effective dates."); BenefitConfiguration x; if (id is null) { x = new() { CompanyId = c }; x.Update(item, r.CalculationMethod, r.CalculationBase, r.Rate, r.FixedAmount, r.EffectiveFrom, r.EffectiveTo, r.SourceReference.Trim()); await benefits.AddConfigurationAsync(x, ct); } else { x = await benefits.GetConfigurationAsync(c, id.Value, ct) ?? throw new NotFoundException("BenefitConfiguration", id.Value); x.Update(item, r.CalculationMethod, r.CalculationBase, r.Rate, r.FixedAmount, r.EffectiveFrom, r.EffectiveTo, r.SourceReference.Trim()); } await unitOfWork.SaveChangesAsync(ct); return ToDto(x); }
    private static void ValidateDates(DateOnly from, DateOnly? to) { if (to < from) throw new RequestValidationException(nameof(to), "EffectiveTo cannot precede EffectiveFrom."); }
    private async Task ValidateAssociationAsync(Guid c, EmployeeBenefitAssociationRequest r, CancellationToken ct)
    {
        _ = await employees.GetByIdAsync(c, r.EmployeeId, ct)
            ?? throw new RequestValidationException(nameof(r.EmployeeId), "The employee does not exist in this company.");
        _ = await benefits.GetItemAsync(c, r.BenefitItemId, ct)
            ?? throw new RequestValidationException(nameof(r.BenefitItemId), "The benefit item does not exist in this company.");
        ValidateDates(r.EffectiveFrom, r.EffectiveTo);
    }
    private async Task<(BenefitItem Item, bool Created)> EnsureDefaultItemAsync(Guid c, string code, string name, PayrollItemCategory category, CancellationToken ct)
    {
        var existing = await benefits.GetItemByCodeAsync(c, code, ct);
        if (existing is not null) return (existing, false);
        var definition = (await definitions.ListAsync(c, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items.FirstOrDefault(x => x.Code == code);
        if (definition is null)
        {
            definition = new PayrollItemDefinition { CompanyId = c, Code = code, Name = name, Category = category, CalculationMethod = CalculationMethod.CountryStatutory, Payer = PayerType.Employer, EffectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow) };
            await definitions.AddAsync(definition, ct);
        }
        var item = new BenefitItem { CompanyId = c, Code = code, Name = name, PayrollItemDefinitionId = definition.Id };
        await benefits.AddItemAsync(item, ct); return (item, true);
    }
    private async Task<int> EnsureConfigurationAsync(
        Guid c,
        BenefitItem item,
        decimal rate,
        DateOnly from,
        CancellationToken ct,
        string? source = null,
        BenefitCalculationBase basis = BenefitCalculationBase.GrossEarnings)
    {
        var existing = (await benefits.ListConfigurationsAsync(c, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items.Any(x => x.BenefitItemId == item.Id && x.EffectiveFrom == from && x.IsActive);
        if (existing) return 0;
        var config = new BenefitConfiguration { CompanyId = c };
        config.Update(item, BenefitCalculationMethod.PercentageOfBase, basis, rate, 0m, from, null, source ?? ColombiaBenefitDefaults.Source);
        await benefits.AddConfigurationAsync(config, ct); return 1;
    }
    private static BenefitConfigurationDto ToDto(BenefitConfiguration x) => new(x.Id, x.BenefitItemId, x.CalculationMethod, x.CalculationBase, x.Rate, x.FixedAmount, x.EffectiveFrom, x.EffectiveTo, x.SourceReference, x.IsActive);
    private static BenefitItemDto ToDto(BenefitItem x) => new(x.Id, x.Code, x.Name, x.PayrollItemDefinitionId, x.IsActive);
    private static EmployeeBenefitAssociationDto ToDto(EmployeeBenefitAssociation x) => new(x.Id, x.EmployeeId, x.BenefitItemId, x.EffectiveFrom, x.EffectiveTo, x.IsActive);
    private static EmployeeArlRiskClassDto ToDto(EmployeeArlRiskClass x) => new(x.Id, x.EmployeeId, x.ArlRiskClassId, x.EffectiveFrom, x.EffectiveTo, x.IsActive);
    private static ArlRiskClassDto ToDto(ArlRiskClass x) => new(x.Id, x.Code, x.Name, x.BenefitItemId, x.Rate, x.SourceReference, x.IsActive);
}
