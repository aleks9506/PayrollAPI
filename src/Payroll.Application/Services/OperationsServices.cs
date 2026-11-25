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
    Task<VacationBalanceDto> GetBalanceAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<PagedResult<VacationTransactionDto>> ListTransactionsAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct);
    Task<VacationTransactionDto> CreateAdjustmentAsync(Guid companyId, Guid employeeId, VacationAdjustmentRequest request, CancellationToken ct);
    Task<VacationTransactionDto> RecordUsageAsync(Guid companyId, Guid employeeId, VacationUsageRequest request, CancellationToken ct);
    Task<VacationTransactionDto> AccrueAsync(Guid companyId, Guid employeeId, AccrueVacationRequest request, CancellationToken ct);
}

public sealed class VacationService(
    ICompanyAccessService access,
    IVacationRepository vacations,
    IEmployeeRepository employees,
    IPayrollRuleRepository rules,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IVacationService
{
    public const string AccrualRuleType = "VacationAccrual";

    private static readonly CompanyRole[] Managers =
        [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll];

    public async Task<VacationBalanceDto> GetBalanceAsync(Guid companyId, Guid employeeId, CancellationToken ct)
    {
        await access.RequireAsync(employees, companyId, employeeId, ct);
        var balance = await vacations.GetBalanceAsync(companyId, employeeId, ct);
        return balance?.ToDto() ?? new VacationBalanceDto(employeeId, default, 0, 0, 0);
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
    /// Accrues days since the last accrual (or hire date) using the effective 'VacationAccrual' rule, which must
    /// define 'daysPerYear' and 'dayCountBasis'. No entitlement is hard-coded.
    /// </summary>
    public async Task<VacationTransactionDto> AccrueAsync(Guid companyId, Guid employeeId, AccrueVacationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Managers, ct);
        var employee = await EnsureEmployeeAsync(companyId, employeeId, ct);

        var rule = (await rules.ListEffectiveAsync(companyId, request.AsOfDate, ct))
            .Where(r => r.RuleType == AccrualRuleType)
            .OrderByDescending(r => r.Version)
            .FirstOrDefault()
            ?? throw new Payroll.Domain.Common.MissingConfigurationException(
                $"No published '{AccrualRuleType}' rule is effective on {request.AsOfDate:yyyy-MM-dd}.");

        var (daysPerYear, basis) = ReadRule(rule);
        var from = await vacations.GetLastAccrualDateAsync(companyId, employeeId, ct) ?? employee.HireDate;
        var elapsed = request.AsOfDate.DayNumber - from.DayNumber;
        if (elapsed <= 0)
        {
            throw new ConflictException("There is nothing to accrue for the requested date.");
        }

        var days = Math.Round(daysPerYear * elapsed / basis, 4, MidpointRounding.AwayFromZero);
        return await ApplyAsync(companyId, employeeId, VacationTransactionType.Accrual, days, request.AsOfDate, $"Rule {rule.RuleType} v{rule.Version}", ct);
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

    private static (decimal DaysPerYear, decimal Basis) ReadRule(PayrollRule rule)
    {
        var daysPerYear = Calculation.RuleParameters.GetDecimal(rule, "daysPerYear");
        var basis = Calculation.RuleParameters.GetDecimal(rule, "dayCountBasis");
        if (basis <= 0)
        {
            throw new Payroll.Domain.Common.MissingConfigurationException("'dayCountBasis' must be greater than zero.");
        }

        return (daysPerYear, basis);
    }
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
