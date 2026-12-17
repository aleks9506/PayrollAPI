using Payroll.Application.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Abstractions;

public interface IUserRepository
{
    Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct);
    Task<IReadOnlyList<UserAccount>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public interface IRefreshTokenStore
{
    Task SaveAsync(RefreshToken token, CancellationToken ct);
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct);
    Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, CancellationToken ct);
}

public interface ICompanyRepository
{
    Task<Company?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<PagedResult<Company>> ListForUserAsync(Guid userId, PageRequest page, CancellationToken ct);
    Task AddAsync(Company company, CancellationToken ct);
}

public interface IMembershipRepository
{
    Task<CompanyMembership?> GetActiveAsync(Guid companyId, Guid userId, CancellationToken ct);
    Task<CompanyMembership?> GetAsync(Guid companyId, Guid userId, CancellationToken ct);
    Task<IReadOnlyList<CompanyMembership>> ListForUserAsync(Guid userId, CancellationToken ct);
    Task<PagedResult<CompanyMembership>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<int> CountActiveAdministratorsAsync(Guid companyId, CancellationToken ct);
    Task AddAsync(CompanyMembership membership, CancellationToken ct);
}

public sealed record EmployeeFilter(string? Search, Guid? TeamId, Guid? RepresentativeId, EmploymentStatus? Status);

public interface IEmployeeRepository
{
    Task<Employee?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<Employee>> ListAsync(Guid companyId, EmployeeFilter filter, PageRequest page, CancellationToken ct);
    Task AddAsync(Employee employee, CancellationToken ct);
    Task<bool> NumberExistsAsync(Guid companyId, string employeeNumber, Guid? excludeId, CancellationToken ct);
    Task<EmployeePaySchedule?> GetCurrentAssignmentAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task AddAssignmentAsync(EmployeePaySchedule assignment, CancellationToken ct);
    Task<IReadOnlyList<Employee>> ListForPayrollAsync(Guid companyId, Guid payScheduleId, DateOnly start, DateOnly end, CancellationToken ct);
}

public interface ITeamRepository
{
    Task<Team?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<Team>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(Team team, CancellationToken ct);
}

public interface IRepresentativeRepository
{
    Task<Representative?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<Representative>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(Representative representative, CancellationToken ct);
}

public interface IDepartmentRepository
{
    Task<Department?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<Department>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(Department department, CancellationToken ct);
    Task<bool> NameExistsAsync(Guid companyId, string name, Guid? excludeId, CancellationToken ct);
    Task<bool> HasEmployeesAsync(Guid companyId, Guid id, CancellationToken ct);
}

public interface IPayScheduleRepository
{
    Task<PaySchedule?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PaySchedule>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(PaySchedule schedule, CancellationToken ct);
}

public interface IPayrollPeriodRepository
{
    Task<PayrollPeriod?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollPeriod>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(PayrollPeriod period, CancellationToken ct);
    Task<bool> OverlapsAsync(Guid companyId, Guid payScheduleId, DateOnly start, DateOnly end, Guid? excludeId, CancellationToken ct);
}

public interface IPayrollItemDefinitionRepository
{
    Task<PayrollItemDefinition?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollItemDefinition>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(PayrollItemDefinition definition, CancellationToken ct);
    Task<bool> CodeExistsAsync(Guid companyId, string code, DateOnly effectiveFrom, Guid? excludeId, CancellationToken ct);
    Task<bool> AnyWithCodeAsync(Guid companyId, string code, CancellationToken ct);
    Task<IReadOnlyList<PayrollItemDefinition>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task<IReadOnlyList<PayrollItemDefinition>> ListByIdsAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public interface IAllowanceConfigurationRepository
{
    Task<PagedResult<AllowanceConfiguration>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<AllowanceConfiguration?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<IReadOnlyList<AllowanceConfiguration>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task<bool> OverlapsAsync(Guid companyId, AllowanceType type, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct);
    Task AddAsync(AllowanceConfiguration configuration, CancellationToken ct);
}

public interface IPayrollRuleRepository
{
    Task<PayrollRule?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollRule>> ListAsync(Guid companyId, string? ruleType, PageRequest page, CancellationToken ct);
    Task AddAsync(PayrollRule rule, CancellationToken ct);
    Task<int> GetLatestVersionAsync(Guid companyId, string ruleType, CancellationToken ct);
    Task<IReadOnlyList<PayrollRule>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task<bool> IsUsedByRunAsync(Guid companyId, Guid ruleId, CancellationToken ct);
}

public interface IPayrollAdjustmentRepository
{
    Task<PayrollAdjustment?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollAdjustment>> ListAsync(Guid companyId, Guid? periodId, PageRequest page, CancellationToken ct);
    Task AddAsync(PayrollAdjustment adjustment, CancellationToken ct);
    Task<IReadOnlyList<PayrollAdjustment>> ListActiveForPeriodAsync(Guid companyId, Guid periodId, CancellationToken ct);
    Task<bool> ExistsActiveForEventAsync(Guid companyId, Guid employeeId, string source, DateOnly eventDate, CancellationToken ct);
}

public interface IPublicHolidayRepository
{
    Task<PublicHoliday?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PublicHoliday?> FindActiveAsync(Guid companyId, string countryCode, DateOnly date, CancellationToken ct);
    Task<IReadOnlyList<PublicHoliday>> ListActiveAsync(Guid companyId, string countryCode, DateOnly from, DateOnly to, CancellationToken ct);
    Task AddAsync(PublicHoliday holiday, CancellationToken ct);
}

public interface IPayrollRunRepository
{
    Task<PayrollRun?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);

    /// <summary>Tracked run including its current lines and rule usage, for recalculation.</summary>
    Task<PayrollRun?> GetForCalculationAsync(Guid companyId, Guid id, CancellationToken ct);

    /// <summary>Tracked run without lines, for state transitions.</summary>
    Task<PayrollRun?> GetForTransitionAsync(Guid companyId, Guid id, CancellationToken ct);

    Task<PagedResult<PayrollRun>> ListAsync(Guid companyId, PayrollRunStatus? status, Guid? periodId, PageRequest page, CancellationToken ct);
    Task AddAsync(PayrollRun run, CancellationToken ct);
    Task<int> GetNextRunNumberAsync(Guid companyId, Guid periodId, CancellationToken ct);
    Task<bool> HasActiveRunAsync(Guid companyId, Guid periodId, CancellationToken ct);
    Task<bool> AnyRunAsync(Guid companyId, Guid periodId, CancellationToken ct);
    Task<bool> IsPeriodLockedAsync(Guid companyId, Guid periodId, CancellationToken ct);
    Task<bool> IsExchangeRateUsedAsync(Guid companyId, Guid exchangeRateId, CancellationToken ct);
    Task<PagedResult<PayrollLine>> ListLinesAsync(Guid companyId, Guid runId, PageRequest page, CancellationToken ct);
    Task<IReadOnlyList<Approval>> ListApprovalsAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<decimal> SumAllowanceForMonthAsync(Guid companyId, Guid employeeId, IReadOnlyCollection<string> itemCodes, int year, int month, Guid excludeRunId, CancellationToken ct);
}

public interface IVacationRepository
{
    /// <summary>Tracked balance row, or null if none exists yet.</summary>
    Task<VacationBalance?> GetBalanceAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task AddBalanceAsync(VacationBalance balance, CancellationToken ct);
    Task AddTransactionAsync(VacationTransaction transaction, CancellationToken ct);
    Task<PagedResult<VacationTransaction>> ListTransactionsAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct);
    Task<DateOnly?> GetLastAccrualDateAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<VacationTransactionTotals> GetTransactionTotalsAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    
    /// <summary>Get vacation entitlement configuration effective for the given date and country.</summary>
    Task<VacationEntitlementConfiguration?> GetEffectiveConfigurationAsync(Guid companyId, string countryCode, DateOnly forDate, CancellationToken ct);
    Task<IReadOnlyList<VacationEntitlementConfiguration>> ListConfigurationsForPeriodAsync(
        Guid companyId, string countryCode, DateOnly from, DateOnly to, CancellationToken ct);
    
    /// <summary>List all entitlement configurations for a company.</summary>
    Task<PagedResult<VacationEntitlementConfiguration>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    
    /// <summary>Get configuration by ID.</summary>
    Task<VacationEntitlementConfiguration?> GetConfigurationByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    
    /// <summary>Add or update an entitlement configuration.</summary>
    Task AddConfigurationAsync(VacationEntitlementConfiguration config, CancellationToken ct);
    
    /// <summary>Remove an entitlement configuration.</summary>
    void RemoveConfiguration(VacationEntitlementConfiguration config);
}

public sealed record VacationTransactionTotals(decimal AccruedDays, decimal UsedDays, decimal AdjustmentDays);

public interface IExchangeRateRepository
{
    Task<ExchangeRate?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<ExchangeRate>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddAsync(ExchangeRate rate, CancellationToken ct);
    void Remove(ExchangeRate rate);
    Task<ExchangeRate?> FindLatestAsync(Guid companyId, string from, string to, DateOnly onOrBefore, CancellationToken ct);
}

public sealed record PayStubLineView(string ItemCode, string ItemName, PayrollItemCategory Category, decimal Amount, string Currency);

public interface IPayStubRepository
{
    Task<PayStub?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayStub>> ListByEmployeeAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct);
    Task AddAsync(PayStub stub, CancellationToken ct);
    Task<bool> ExistsAsync(Guid companyId, Guid runId, Guid employeeId, CancellationToken ct);
    Task<IReadOnlyList<PayStubLineView>> GetLinesAsync(Guid companyId, Guid runId, Guid employeeId, CancellationToken ct);
}

public sealed record ReportLineTotal(
    Guid RunId,
    Guid? RepresentativeId,
    PayrollItemCategory Category,
    decimal Total,
    decimal? UsdRate,
    DateOnly? UsdRateDate);

public sealed record ReportLineDetail(
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string Position,
    Guid? TeamId,
    string? TeamName,
    Guid? RepresentativeId,
    string? RepresentativeName,
    string ItemCode,
    string ItemName,
    PayrollItemCategory Category,
    CalculationMethod CalculationMethod,
    decimal Amount,
    string Currency,
    decimal? UsdRate,
    DateOnly? UsdRateDate);

public interface IPayrollReportRepository
{
    /// <summary>Totals per run, representative and category for reportable runs of the period.</summary>
    Task<IReadOnlyList<ReportLineTotal>> GetLineTotalsAsync(Guid companyId, Guid periodId, bool includeUnfinalized, CancellationToken ct);
    Task<IReadOnlyList<ReportLineDetail>> GetLineDetailsAsync(
        Guid companyId, Guid periodId, Guid? employeeId, Guid? teamId, bool includeUnfinalized, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, string>> GetRepresentativeNamesAsync(Guid companyId, CancellationToken ct);
}

public interface IAuditEventRepository
{
    Task AddAsync(AuditEvent auditEvent, CancellationToken ct);
    Task<AuditEvent?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<AuditEvent>> ListAsync(Guid companyId, DateTime? from, DateTime? to, string? entityType, PageRequest page, CancellationToken ct);
}
