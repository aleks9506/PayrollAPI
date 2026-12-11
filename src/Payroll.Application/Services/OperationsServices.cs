using System.Text.Json;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public static class EmployeeDataAccess
{
    /// <summary>
    /// Staff roles may access any employee of the company; the Employee role only the record linked to its own user.
    /// </summary>
    public static async Task RequireAsync(
        this ICompanyAccessService access, IEmployeeRepository employees, Guid companyId, Guid employeeId, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        var employee = await employees.GetByIdAsync(companyId, employeeId, ct) ?? throw new NotFoundException("Employee", employeeId);

        if (membership.Role == CompanyRole.Employee && employee.UserId != membership.UserId)
        {
            throw new ForbiddenException();
        }
    }
}

public interface IVacationService
{
    Task<VacationBalanceDto> GetBalanceAsync(Guid companyId, Guid employeeId, DateOnly? asOfDate, CancellationToken ct);
    Task<PagedResult<VacationTransactionDto>> ListTransactionsAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct);
    Task<VacationTransactionDto> CreateAdjustmentAsync(Guid companyId, Guid employeeId, VacationAdjustmentRequest request, CancellationToken ct);
    Task<VacationTransactionDto> RecordUsageAsync(Guid companyId, Guid employeeId, VacationUsageRequest request, CancellationToken ct);
    Task<VacationTransactionDto> AccrueAsync(Guid companyId, Guid employeeId, AccrueVacationRequest request, CancellationToken ct);
}

public sealed class VacationService(
    ICompanyAccessService access,
    IVacationRepository vacations,
    IEmployeeRepository employees,
    ICompanyRepository companies,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IVacationService
{
    private static readonly CompanyRole[] Managers =
        [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll];

    public async Task<VacationBalanceDto> GetBalanceAsync(
        Guid companyId, Guid employeeId, DateOnly? asOfDate, CancellationToken ct)
    {
        await access.RequireAsync(employees, companyId, employeeId, ct);
        var employee = await EnsureEmployeeAsync(companyId, employeeId, ct);
        var effectiveAsOfDate = asOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var balance = await vacations.GetBalanceAsync(companyId, employeeId, ct);
        var totals = await vacations.GetTransactionTotalsAsync(companyId, employeeId, ct);
        var lastAccrualDate = await vacations.GetLastAccrualDateAsync(companyId, employeeId, ct);
        var projectionStart = lastAccrualDate ?? employee.HireDate;
        var countryCode = (await companies.GetByIdAsync(companyId, ct))?.CountryCode
            ?? throw new NotFoundException("Company", companyId);
        var configurations = await vacations.ListConfigurationsForPeriodAsync(
            companyId, countryCode, projectionStart, effectiveAsOfDate, ct);
        var projected = VacationAccrualCalculator.Calculate(projectionStart, effectiveAsOfDate, configurations);
        var accrued = totals.AccruedDays + totals.AdjustmentDays + projected;
        var used = totals.UsedDays;

        if (balance is not null && totals is { AccruedDays: 0m, UsedDays: 0m, AdjustmentDays: 0m })
        {
            accrued = balance.AccruedDays + projected;
            used = balance.UsedDays;
        }

        return new VacationBalanceDto(employeeId, effectiveAsOfDate, accrued, used, accrued - used);
    }

    public async Task<PagedResult<VacationTransactionDto>> ListTransactionsAsync(
        Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(employees, companyId, employeeId, ct);
        return (await vacations.ListTransactionsAsync(companyId, employeeId, page, ct)).Map(t => t.ToDto());
    }

    public async Task<VacationTransactionDto> CreateAdjustmentAsync(
        Guid companyId, Guid employeeId, VacationAdjustmentRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Managers, ct);
        await EnsureEmployeeAsync(companyId, employeeId, ct);
        if (request.Days == 0)
        {
            throw new RequestValidationException(nameof(request.Days), "An adjustment must change the balance.");
        }

        return await ApplyAsync(companyId, employeeId, VacationTransactionType.Adjustment, request.Days, request.Date, request.Reason, ct);
    }

    public async Task<VacationTransactionDto> RecordUsageAsync(
        Guid companyId, Guid employeeId, VacationUsageRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        await EnsureEmployeeAsync(companyId, employeeId, ct);

        var balance = await vacations.GetBalanceAsync(companyId, employeeId, ct);
        if ((balance?.AvailableDays ?? 0) < request.Days)
        {
            throw new ConflictException("The employee does not have enough available vacation days.");
        }

        return await ApplyAsync(companyId, employeeId, VacationTransactionType.Use, request.Days, request.Date, request.Reason, ct);
    }

    /// <summary>
    /// Accrues days since the last accrual (or hire date) using effective-dated vacation entitlement
    /// configuration. No entitlement is hard-coded.
    /// </summary>
    public async Task<VacationTransactionDto> AccrueAsync(Guid companyId, Guid employeeId, AccrueVacationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Managers, ct);
        var employee = await EnsureEmployeeAsync(companyId, employeeId, ct);

        var from = await vacations.GetLastAccrualDateAsync(companyId, employeeId, ct) ?? employee.HireDate;
        if (request.AsOfDate <= from)
        {
            throw new ConflictException("There is nothing to accrue for the requested date.");
        }

        var countryCode = (await companies.GetByIdAsync(companyId, ct))?.CountryCode
            ?? throw new NotFoundException("Company", companyId);
        var configurations = await vacations.ListConfigurationsForPeriodAsync(
            companyId, countryCode, from, request.AsOfDate, ct);
        var days = VacationAccrualCalculator.Calculate(from, request.AsOfDate, configurations);
        return await ApplyAsync(companyId, employeeId, VacationTransactionType.Accrual, days, request.AsOfDate,
            "Configured vacation entitlement", ct);
    }

    private async Task<VacationTransactionDto> ApplyAsync(
        Guid companyId, Guid employeeId, VacationTransactionType type, decimal days, DateOnly date, string? reason, CancellationToken ct)
    {
        var transaction = new VacationTransaction
        {
            CompanyId = companyId,
            EmployeeId = employeeId,
            Type = type,
            Days = days,
            Date = date,
            Reason = reason
        };

        var balance = await vacations.GetBalanceAsync(companyId, employeeId, ct);
        if (balance is null)
        {
            balance = new VacationBalance { CompanyId = companyId, EmployeeId = employeeId };
            await vacations.AddBalanceAsync(balance, ct);
        }

        balance.Apply(transaction);
        await vacations.AddTransactionAsync(transaction, ct);
        await audit.RecordAsync(companyId, $"Vacation.{type}", nameof(VacationTransaction), transaction.Id, new { employeeId, days }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return transaction.ToDto();
    }

    private async Task<Employee> EnsureEmployeeAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        await employees.GetByIdAsync(companyId, employeeId, ct) ?? throw new NotFoundException("Employee", employeeId);

}

public interface IExchangeRateService
{
    Task<ExchangeRateDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<ExchangeRateDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<ExchangeRateDto> CreateAsync(Guid companyId, ExchangeRateRequest request, CancellationToken ct);
    Task<ExchangeRateDto> UpdateAsync(Guid companyId, Guid id, ExchangeRateRequest request, CancellationToken ct);
    Task DeleteAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class ExchangeRateService(
    ICompanyAccessService access,
    IExchangeRateRepository rates,
    IPayrollRunRepository runs,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IExchangeRateService
{
    public async Task<ExchangeRateDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await rates.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("ExchangeRate", id)).ToDto();
    }

    public async Task<PagedResult<ExchangeRateDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await rates.ListAsync(companyId, page, ct)).Map(r => r.ToDto());
    }

    public async Task<ExchangeRateDto> CreateAsync(Guid companyId, ExchangeRateRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        Validate(request);

        var rate = new ExchangeRate
        {
            CompanyId = companyId,
            FromCurrency = request.FromCurrency.ToUpperInvariant(),
            ToCurrency = request.ToCurrency.ToUpperInvariant(),
            Rate = request.Rate,
            RateDate = request.RateDate,
            Source = request.Source.Trim()
        };
        await rates.AddAsync(rate, ct);
        await audit.RecordAsync(companyId, "ExchangeRate.Created", nameof(ExchangeRate), rate.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rate.ToDto();
    }

    public async Task<ExchangeRateDto> UpdateAsync(Guid companyId, Guid id, ExchangeRateRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var rate = await rates.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("ExchangeRate", id);
        await EnsureUnusedAsync(companyId, id, ct);
        Validate(request);

        rate.FromCurrency = request.FromCurrency.ToUpperInvariant();
        rate.ToCurrency = request.ToCurrency.ToUpperInvariant();
        rate.Rate = request.Rate;
        rate.RateDate = request.RateDate;
        rate.Source = request.Source.Trim();
        await audit.RecordAsync(companyId, "ExchangeRate.Updated", nameof(ExchangeRate), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rate.ToDto();
    }

    public async Task DeleteAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var rate = await rates.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("ExchangeRate", id);
        await EnsureUnusedAsync(companyId, id, ct);

        rates.Remove(rate);
        await audit.RecordAsync(companyId, "ExchangeRate.Deleted", nameof(ExchangeRate), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureUnusedAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        if (await runs.IsExchangeRateUsedAsync(companyId, id, ct))
        {
            throw new ConflictException("The exchange rate was used by a payroll run and cannot be changed or deleted.");
        }
    }

    private static void Validate(ExchangeRateRequest request)
    {
        if (string.Equals(request.FromCurrency, request.ToCurrency, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestValidationException(nameof(request.ToCurrency), "The currencies must differ.");
        }
    }
}

public interface IAuditQueryService
{
    Task<PagedResult<AuditEventDto>> ListAsync(Guid companyId, DateTime? from, DateTime? to, string? entityType, PageRequest page, CancellationToken ct);
    Task<AuditEventDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class AuditQueryService(ICompanyAccessService access, IAuditEventRepository events) : IAuditQueryService
{
    public async Task<PagedResult<AuditEventDto>> ListAsync(
        Guid companyId, DateTime? from, DateTime? to, string? entityType, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        return (await events.ListAsync(companyId, from, to, entityType, page, ct)).Map(e => e.ToDto());
    }

    public async Task<AuditEventDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        return (await events.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("AuditEvent", id)).ToDto();
    }
}

public interface IVacationEntitlementConfigurationService
{
    Task<VacationEntitlementConfigurationDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<VacationEntitlementConfigurationDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<VacationEntitlementConfigurationDto> CreateAsync(Guid companyId, CreateVacationEntitlementConfigurationRequest request, CancellationToken ct);
    Task<VacationEntitlementConfigurationDto> UpdateAsync(Guid companyId, Guid id, UpdateVacationEntitlementConfigurationRequest request, CancellationToken ct);
    Task DeleteAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class VacationEntitlementConfigurationService(
    ICompanyAccessService access,
    IVacationRepository vacations,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IVacationEntitlementConfigurationService
{
    private static readonly CompanyRole[] Administrators = [CompanyRole.Administrator, CompanyRole.HumanResources];

    public async Task<VacationEntitlementConfigurationDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await vacations.GetConfigurationByIdAsync(companyId, id, ct) ??
            throw new NotFoundException("VacationEntitlementConfiguration", id)).ToDto();
    }

    public async Task<PagedResult<VacationEntitlementConfigurationDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await vacations.ListConfigurationsAsync(companyId, page, ct)).Map(c => c.ToDto());
    }

    public async Task<VacationEntitlementConfigurationDto> CreateAsync(
        Guid companyId, CreateVacationEntitlementConfigurationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Administrators, ct);
        Validate(request);

        if (request.EffectiveTo.HasValue && request.EffectiveTo < request.EffectiveFrom)
        {
            throw new RequestValidationException(nameof(request.EffectiveTo), "EffectiveTo must not be before EffectiveFrom.");
        }

        var config = new VacationEntitlementConfiguration
        {
            CompanyId = companyId,
            CountryCode = request.CountryCode,
            EntitlementDays = request.EntitlementDays,
            Unit = request.Unit,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = request.EffectiveTo,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        await vacations.AddConfigurationAsync(config, ct);
        await audit.RecordAsync(companyId, "VacationEntitlementConfiguration.Created", nameof(VacationEntitlementConfiguration), config.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return config.ToDto();
    }

    public async Task<VacationEntitlementConfigurationDto> UpdateAsync(
        Guid companyId, Guid id, UpdateVacationEntitlementConfigurationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Administrators, ct);
        var config = await vacations.GetConfigurationByIdAsync(companyId, id, ct) ??
            throw new NotFoundException("VacationEntitlementConfiguration", id);

        config.EntitlementDays = request.EntitlementDays;
        config.EffectiveTo = request.EffectiveTo;
        config.IsActive = request.IsActive;

        if (config.EffectiveTo.HasValue && config.EffectiveTo < config.EffectiveFrom)
        {
            throw new RequestValidationException(nameof(request.EffectiveTo), "EffectiveTo must not be before EffectiveFrom.");
        }

        await audit.RecordAsync(companyId, "VacationEntitlementConfiguration.Updated", nameof(VacationEntitlementConfiguration), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return config.ToDto();
    }

    public async Task DeleteAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Administrators, ct);
        var config = await vacations.GetConfigurationByIdAsync(companyId, id, ct) ??
            throw new NotFoundException("VacationEntitlementConfiguration", id);

        vacations.RemoveConfiguration(config);
        await audit.RecordAsync(companyId, "VacationEntitlementConfiguration.Deleted", nameof(VacationEntitlementConfiguration), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static void Validate(CreateVacationEntitlementConfigurationRequest request)
    {
        if (request.EntitlementDays <= 0)
        {
            throw new RequestValidationException(nameof(request.EntitlementDays), "Entitlement days must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(request.Unit))
        {
            throw new RequestValidationException(nameof(request.Unit), "Unit is required.");
        }
    }
}
