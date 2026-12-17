using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Infrastructure.Persistence.Repositories;

internal static class QueryExtensions
{
    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> query, PageRequest page, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        var items = await query.Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);
        return new PagedResult<T>(items, page.SafePage, page.SafePageSize, total);
    }

    public static DateTime AsUtc(this DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

internal sealed class UserRepository(PayrollDbContext db) : IUserRepository
{
    public Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct)
    {
        var normalized = email.ToLower();
        return db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalized, ct);
    }

    public async Task<IReadOnlyList<UserAccount>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .ToListAsync(ct);
}

internal sealed class RefreshTokenStore(PayrollDbContext db) : IRefreshTokenStore
{
    public async Task SaveAsync(RefreshToken token, CancellationToken ct) => await db.RefreshTokens.AddAsync(token, ct);

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, CancellationToken ct)
    {
        var tokens = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var token in tokens)
        {
            token.Revoke(utcNow);
        }
    }
}

internal sealed class CompanyRepository(PayrollDbContext db) : ICompanyRepository
{
    public Task<Company?> GetByIdAsync(Guid id, CancellationToken ct) => db.Companies.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<PagedResult<Company>> ListForUserAsync(Guid userId, PageRequest page, CancellationToken ct) =>
        db.Companies
            .Where(c => db.Memberships.Any(m => m.CompanyId == c.Id && m.UserId == userId && m.IsActive))
            .OrderBy(c => c.LegalName).ThenBy(c => c.Id)
            .ToPagedAsync(page, ct);

    public async Task AddAsync(Company company, CancellationToken ct) => await db.Companies.AddAsync(company, ct);
}

internal sealed class MembershipRepository(PayrollDbContext db) : IMembershipRepository
{
    public Task<CompanyMembership?> GetActiveAsync(Guid companyId, Guid userId, CancellationToken ct) =>
        (from m in db.Memberships
         join c in db.Companies on m.CompanyId equals c.Id
         where m.CompanyId == companyId && m.UserId == userId && m.IsActive && c.IsActive
         select m).FirstOrDefaultAsync(ct);

    public Task<CompanyMembership?> GetAsync(Guid companyId, Guid userId, CancellationToken ct) =>
        db.Memberships.FirstOrDefaultAsync(m => m.CompanyId == companyId && m.UserId == userId, ct);

    public async Task<IReadOnlyList<CompanyMembership>> ListForUserAsync(Guid userId, CancellationToken ct) =>
        await db.Memberships.AsNoTracking().Where(m => m.UserId == userId && m.IsActive).ToListAsync(ct);

    public Task<PagedResult<CompanyMembership>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.Memberships.AsNoTracking().Where(m => m.CompanyId == companyId).OrderBy(m => m.Id).ToPagedAsync(page, ct);

    public Task<int> CountActiveAdministratorsAsync(Guid companyId, CancellationToken ct) =>
        db.Memberships.CountAsync(m => m.CompanyId == companyId && m.IsActive && m.Role == CompanyRole.Administrator, ct);

    public async Task AddAsync(CompanyMembership membership, CancellationToken ct) => await db.Memberships.AddAsync(membership, ct);
}

internal sealed class EmployeeRepository(PayrollDbContext db) : IEmployeeRepository
{
    public Task<Employee?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Employees.Include(e => e.Department).FirstOrDefaultAsync(e => e.CompanyId == companyId && e.Id == id, ct);

    public Task<PagedResult<Employee>> ListAsync(Guid companyId, EmployeeFilter filter, PageRequest page, CancellationToken ct)
    {
        var query = db.Employees.AsNoTracking().Include(e => e.Department).Where(e => e.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = $"%{filter.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(e => EF.Functions.ILike(e.FirstName, term) || EF.Functions.ILike(e.LastName, term)
                || EF.Functions.ILike(e.EmployeeNumber, term));
        }

        if (filter.TeamId is { } teamId) query = query.Where(e => e.TeamId == teamId);
        if (filter.RepresentativeId is { } repId) query = query.Where(e => e.RepresentativeId == repId);
        if (filter.Status is { } status) query = query.Where(e => e.EmploymentStatus == status);

        return query.OrderBy(e => e.LastName).ThenBy(e => e.FirstName).ThenBy(e => e.Id).ToPagedAsync(page, ct);
    }

    public async Task AddAsync(Employee employee, CancellationToken ct) => await db.Employees.AddAsync(employee, ct);

    public Task<bool> NumberExistsAsync(Guid companyId, string employeeNumber, Guid? excludeId, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.CompanyId == companyId && e.EmployeeNumber == employeeNumber && e.Id != excludeId, ct);

    public Task<EmployeePaySchedule?> GetCurrentAssignmentAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        db.EmployeePaySchedules
            .Where(a => a.CompanyId == companyId && a.EmployeeId == employeeId && a.EffectiveTo == null)
            .OrderByDescending(a => a.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

    public async Task AddAssignmentAsync(EmployeePaySchedule assignment, CancellationToken ct) =>
        await db.EmployeePaySchedules.AddAsync(assignment, ct);

    public async Task<IReadOnlyList<Employee>> ListForPayrollAsync(
        Guid companyId, Guid payScheduleId, DateOnly start, DateOnly end, CancellationToken ct) =>
        await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Where(e => e.CompanyId == companyId
                && e.EmploymentStatus == EmploymentStatus.Active
                && e.HireDate <= end && (e.EndDate == null || e.EndDate >= start)
                && db.EmployeePaySchedules.Any(a => a.CompanyId == companyId && a.EmployeeId == e.Id
                    && a.PayScheduleId == payScheduleId && a.EffectiveFrom <= end
                    && (a.EffectiveTo == null || a.EffectiveTo >= start)))
            .OrderBy(e => e.EmployeeNumber)
            .ToListAsync(ct);
}

internal sealed class TeamRepository(PayrollDbContext db) : ITeamRepository
{
    public Task<Team?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Teams.FirstOrDefaultAsync(t => t.CompanyId == companyId && t.Id == id, ct);

    public Task<PagedResult<Team>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.Teams.AsNoTracking().Where(t => t.CompanyId == companyId).OrderBy(t => t.Name).ThenBy(t => t.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(Team team, CancellationToken ct) => await db.Teams.AddAsync(team, ct);
}

internal sealed class RepresentativeRepository(PayrollDbContext db) : IRepresentativeRepository
{
    public Task<Representative?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Representatives.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PagedResult<Representative>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.Representatives.AsNoTracking().Where(r => r.CompanyId == companyId).OrderBy(r => r.Name).ThenBy(r => r.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(Representative representative, CancellationToken ct) =>
        await db.Representatives.AddAsync(representative, ct);
}

internal sealed class DepartmentRepository(PayrollDbContext db) : IDepartmentRepository
{
    public Task<Department?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Departments.FirstOrDefaultAsync(d => d.CompanyId == companyId && d.Id == id, ct);

    public Task<PagedResult<Department>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.Departments.AsNoTracking().Where(d => d.CompanyId == companyId)
            .OrderBy(d => d.Name).ThenBy(d => d.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(Department department, CancellationToken ct) =>
        await db.Departments.AddAsync(department, ct);

    public Task<bool> NameExistsAsync(Guid companyId, string name, Guid? excludeId, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.CompanyId == companyId && d.NameNormalized == name.Trim().ToUpper() && d.Id != excludeId, ct);

    public Task<bool> HasEmployeesAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.CompanyId == companyId && e.DepartmentId == id, ct);
}

internal sealed class PayScheduleRepository(PayrollDbContext db) : IPayScheduleRepository
{
    public Task<PaySchedule?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PaySchedules.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Id == id, ct);

    public Task<PagedResult<PaySchedule>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.PaySchedules.AsNoTracking().Where(s => s.CompanyId == companyId).OrderBy(s => s.Name).ThenBy(s => s.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(PaySchedule schedule, CancellationToken ct) => await db.PaySchedules.AddAsync(schedule, ct);
}

internal sealed class PayrollPeriodRepository(PayrollDbContext db) : IPayrollPeriodRepository
{
    public Task<PayrollPeriod?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollPeriods.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.Id == id, ct);

    public Task<PagedResult<PayrollPeriod>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.PayrollPeriods.AsNoTracking().Where(p => p.CompanyId == companyId)
            .OrderByDescending(p => p.StartDate).ThenBy(p => p.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(PayrollPeriod period, CancellationToken ct) => await db.PayrollPeriods.AddAsync(period, ct);

    public Task<bool> OverlapsAsync(Guid companyId, Guid payScheduleId, DateOnly start, DateOnly end, Guid? excludeId, CancellationToken ct) =>
        db.PayrollPeriods.AnyAsync(p => p.CompanyId == companyId && p.PayScheduleId == payScheduleId
            && p.Status == PayrollPeriodStatus.Open && p.Id != excludeId && p.StartDate <= end && p.EndDate >= start, ct);
}

internal sealed class PayrollItemDefinitionRepository(PayrollDbContext db) : IPayrollItemDefinitionRepository
{
    public Task<PayrollItemDefinition?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollItemDefinitions.FirstOrDefaultAsync(d => d.CompanyId == companyId && d.Id == id, ct);

    public Task<PagedResult<PayrollItemDefinition>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.PayrollItemDefinitions.AsNoTracking().Where(d => d.CompanyId == companyId)
            .OrderBy(d => d.Code).ThenByDescending(d => d.EffectiveFrom).ToPagedAsync(page, ct);

    public async Task AddAsync(PayrollItemDefinition definition, CancellationToken ct) =>
        await db.PayrollItemDefinitions.AddAsync(definition, ct);

    public Task<bool> CodeExistsAsync(Guid companyId, string code, DateOnly effectiveFrom, Guid? excludeId, CancellationToken ct) =>
        db.PayrollItemDefinitions.AnyAsync(d => d.CompanyId == companyId && d.Code == code
            && d.EffectiveFrom == effectiveFrom && d.Id != excludeId, ct);

    public Task<bool> AnyWithCodeAsync(Guid companyId, string code, CancellationToken ct) =>
        db.PayrollItemDefinitions.AnyAsync(d => d.CompanyId == companyId && d.Code == code, ct);

    public async Task<IReadOnlyList<PayrollItemDefinition>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct) =>
        await db.PayrollItemDefinitions.AsNoTracking()
            .Where(d => d.CompanyId == companyId && d.IsActive && d.EffectiveFrom <= date && (d.EffectiveTo == null || d.EffectiveTo >= date))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PayrollItemDefinition>> ListByIdsAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.PayrollItemDefinitions.AsNoTracking().Where(d => d.CompanyId == companyId && ids.Contains(d.Id)).ToListAsync(ct);
}

internal sealed class AllowanceConfigurationRepository(PayrollDbContext db) : IAllowanceConfigurationRepository
{
    public Task<PagedResult<AllowanceConfiguration>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.AllowanceConfigurations.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Type).ThenByDescending(x => x.EffectiveFrom).ToPagedAsync(page, ct);

    public Task<AllowanceConfiguration?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.AllowanceConfigurations.FirstOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public async Task<IReadOnlyList<AllowanceConfiguration>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct) =>
        await db.AllowanceConfigurations.AsNoTracking()
            .Where(x => x.CompanyId == companyId && x.IsActive && x.EffectiveFrom <= date
                && (x.EffectiveTo == null || x.EffectiveTo >= date))
            .ToListAsync(ct);

    public Task<bool> OverlapsAsync(Guid companyId, AllowanceType type, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct) =>
        db.AllowanceConfigurations.AnyAsync(x => x.CompanyId == companyId && x.Type == type && x.Id != excludeId
            && x.IsActive && x.EffectiveFrom <= (to ?? DateOnly.MaxValue)
            && (x.EffectiveTo == null || x.EffectiveTo >= from), ct);

    public async Task AddAsync(AllowanceConfiguration configuration, CancellationToken ct) =>
        await db.AllowanceConfigurations.AddAsync(configuration, ct);
}

internal sealed class PayrollRuleRepository(PayrollDbContext db) : IPayrollRuleRepository
{
    public Task<PayrollRule?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollRules.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PagedResult<PayrollRule>> ListAsync(Guid companyId, string? ruleType, PageRequest page, CancellationToken ct)
    {
        var query = db.PayrollRules.AsNoTracking().Where(r => r.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(ruleType)) query = query.Where(r => r.RuleType == ruleType);
        return query.OrderBy(r => r.RuleType).ThenByDescending(r => r.Version).ToPagedAsync(page, ct);
    }

    public async Task AddAsync(PayrollRule rule, CancellationToken ct) => await db.PayrollRules.AddAsync(rule, ct);

    public async Task<int> GetLatestVersionAsync(Guid companyId, string ruleType, CancellationToken ct) =>
        await db.PayrollRules.Where(r => r.CompanyId == companyId && r.RuleType == ruleType).MaxAsync(r => (int?)r.Version, ct) ?? 0;

    public async Task<IReadOnlyList<PayrollRule>> ListEffectiveAsync(Guid companyId, DateOnly date, CancellationToken ct) =>
        await db.PayrollRules.AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.IsActive && !r.IsDraft
                && r.EffectiveFrom <= date && (r.EffectiveTo == null || r.EffectiveTo >= date))
            .ToListAsync(ct);

    public Task<bool> IsUsedByRunAsync(Guid companyId, Guid ruleId, CancellationToken ct) =>
        db.PayrollRunRules.AnyAsync(r => r.CompanyId == companyId && r.PayrollRuleId == ruleId, ct);
}

internal sealed class PayrollAdjustmentRepository(PayrollDbContext db) : IPayrollAdjustmentRepository
{
    public Task<PayrollAdjustment?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollAdjustments.FirstOrDefaultAsync(a => a.CompanyId == companyId && a.Id == id, ct);

    public Task<PagedResult<PayrollAdjustment>> ListAsync(Guid companyId, Guid? periodId, PageRequest page, CancellationToken ct)
    {
        var query = db.PayrollAdjustments.AsNoTracking().Where(a => a.CompanyId == companyId);
        if (periodId is { } id) query = query.Where(a => a.PayrollPeriodId == id);
        return query.OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id).ToPagedAsync(page, ct);
    }

    public async Task AddAsync(PayrollAdjustment adjustment, CancellationToken ct) => await db.PayrollAdjustments.AddAsync(adjustment, ct);

    public async Task<IReadOnlyList<PayrollAdjustment>> ListActiveForPeriodAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        await db.PayrollAdjustments.AsNoTracking()
            .Where(a => a.CompanyId == companyId && a.PayrollPeriodId == periodId && !a.IsCancelled)
            .ToListAsync(ct);

    public Task<bool> ExistsActiveForEventAsync(Guid companyId, Guid employeeId, string source, DateOnly eventDate, CancellationToken ct) =>
        db.PayrollAdjustments.AnyAsync(a => a.CompanyId == companyId && a.EmployeeId == employeeId
            && a.Source == source && a.EventDate == eventDate && !a.IsCancelled, ct);
}

internal sealed class PublicHolidayRepository(PayrollDbContext db) : IPublicHolidayRepository
{
    public Task<PublicHoliday?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PublicHolidays.FirstOrDefaultAsync(h => h.CompanyId == companyId && h.Id == id, ct);

    public Task<PublicHoliday?> FindActiveAsync(Guid companyId, string countryCode, DateOnly date, CancellationToken ct) =>
        db.PublicHolidays.AsNoTracking()
            .FirstOrDefaultAsync(h => h.CompanyId == companyId && h.CountryCode == countryCode && h.IsActive && h.Date == date, ct);

    public async Task<IReadOnlyList<PublicHoliday>> ListActiveAsync(Guid companyId, string countryCode, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.PublicHolidays.AsNoTracking()
            .Where(h => h.CompanyId == companyId && h.CountryCode == countryCode && h.IsActive && h.Date >= from && h.Date <= to)
            .OrderBy(h => h.Date)
            .ToListAsync(ct);

    public async Task AddAsync(PublicHoliday holiday, CancellationToken ct) => await db.PublicHolidays.AddAsync(holiday, ct);
}

internal sealed class PayrollRunRepository(PayrollDbContext db) : IPayrollRunRepository
{
    public Task<PayrollRun?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PayrollRun?> GetForCalculationAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollRuns.Include(r => r.Lines).Include(r => r.Rules)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PayrollRun?> GetForTransitionAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayrollRuns.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PagedResult<PayrollRun>> ListAsync(
        Guid companyId, PayrollRunStatus? status, Guid? periodId, PageRequest page, CancellationToken ct)
    {
        var query = db.PayrollRuns.AsNoTracking().Where(r => r.CompanyId == companyId);
        if (status is { } s) query = query.Where(r => r.Status == s);
        if (periodId is { } p) query = query.Where(r => r.PayrollPeriodId == p);
        return query.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToPagedAsync(page, ct);
    }

    public async Task AddAsync(PayrollRun run, CancellationToken ct) => await db.PayrollRuns.AddAsync(run, ct);

    public async Task<int> GetNextRunNumberAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        (await db.PayrollRuns.Where(r => r.CompanyId == companyId && r.PayrollPeriodId == periodId)
            .MaxAsync(r => (int?)r.RunNumber, ct) ?? 0) + 1;

    public Task<bool> HasActiveRunAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        db.PayrollRuns.AnyAsync(r => r.CompanyId == companyId && r.PayrollPeriodId == periodId
            && r.Status != PayrollRunStatus.Cancelled, ct);

    public Task<bool> AnyRunAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        db.PayrollRuns.AnyAsync(r => r.CompanyId == companyId && r.PayrollPeriodId == periodId, ct);

    public Task<bool> IsPeriodLockedAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        db.PayrollRuns.AnyAsync(r => r.CompanyId == companyId && r.PayrollPeriodId == periodId
            && (r.Status == PayrollRunStatus.Submitted || r.Status == PayrollRunStatus.Approved || r.Status == PayrollRunStatus.Closed), ct);

    public Task<bool> IsExchangeRateUsedAsync(Guid companyId, Guid exchangeRateId, CancellationToken ct) =>
        db.PayrollRuns.AnyAsync(r => r.CompanyId == companyId && r.UsdExchangeRateId == exchangeRateId, ct);

    public Task<PagedResult<PayrollLine>> ListLinesAsync(Guid companyId, Guid runId, PageRequest page, CancellationToken ct) =>
        db.PayrollLines.AsNoTracking().Where(l => l.CompanyId == companyId && l.PayrollRunId == runId)
            .OrderBy(l => l.EmployeeId).ThenBy(l => l.Category).ThenBy(l => l.Id).ToPagedAsync(page, ct);

    public async Task<IReadOnlyList<Approval>> ListApprovalsAsync(Guid companyId, Guid runId, CancellationToken ct) =>
        await db.Approvals.AsNoTracking().Where(a => a.CompanyId == companyId && a.PayrollRunId == runId)
            .OrderBy(a => a.DecidedAtUtc).ToListAsync(ct);

    public async Task<decimal> SumAllowanceForMonthAsync(Guid companyId, Guid employeeId, IReadOnlyCollection<string> itemCodes, int year, int month, Guid excludeRunId, CancellationToken ct) =>
        await (from line in db.PayrollLines
         join run in db.PayrollRuns on line.PayrollRunId equals run.Id
         join period in db.PayrollPeriods on run.PayrollPeriodId equals period.Id
         join definition in db.PayrollItemDefinitions on line.ItemDefinitionId equals definition.Id
         where line.CompanyId == companyId && line.EmployeeId == employeeId && run.Id != excludeRunId
             && itemCodes.Contains(definition.Code)
             && period.StartDate <= new DateOnly(year, month, 1).AddMonths(1).AddDays(-1)
             && period.EndDate >= new DateOnly(year, month, 1)
             && run.Status != PayrollRunStatus.Cancelled
         select line.Amount)
                .SumAsync(ct);
}

internal sealed class VacationRepository(PayrollDbContext db) : IVacationRepository
{
    public Task<VacationBalance?> GetBalanceAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        db.VacationBalances.FirstOrDefaultAsync(b => b.CompanyId == companyId && b.EmployeeId == employeeId, ct);

    public async Task AddBalanceAsync(VacationBalance balance, CancellationToken ct) => await db.VacationBalances.AddAsync(balance, ct);

    public async Task AddTransactionAsync(VacationTransaction transaction, CancellationToken ct) =>
        await db.VacationTransactions.AddAsync(transaction, ct);

    public Task<PagedResult<VacationTransaction>> ListTransactionsAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct) =>
        db.VacationTransactions.AsNoTracking().Where(t => t.CompanyId == companyId && t.EmployeeId == employeeId)
            .OrderByDescending(t => t.Date).ThenBy(t => t.Id).ToPagedAsync(page, ct);

    public Task<DateOnly?> GetLastAccrualDateAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        db.VacationTransactions
            .Where(t => t.CompanyId == companyId && t.EmployeeId == employeeId && t.Type == VacationTransactionType.Accrual)
            .MaxAsync(t => (DateOnly?)t.Date, ct);

    public async Task<VacationTransactionTotals> GetTransactionTotalsAsync(Guid companyId, Guid employeeId, CancellationToken ct)
    {
        var totals = await db.VacationTransactions
            .Where(t => t.CompanyId == companyId && t.EmployeeId == employeeId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                AccruedDays = g.Where(t => t.Type == VacationTransactionType.Accrual).Sum(t => (decimal?)t.Days) ?? 0m,
                UsedDays = g.Where(t => t.Type == VacationTransactionType.Use).Sum(t => (decimal?)t.Days) ?? 0m,
                AdjustmentDays = g.Where(t => t.Type == VacationTransactionType.Adjustment).Sum(t => (decimal?)t.Days) ?? 0m
            })
            .FirstOrDefaultAsync(ct);

        return totals is null
            ? new VacationTransactionTotals(0m, 0m, 0m)
            : new VacationTransactionTotals(totals.AccruedDays, totals.UsedDays, totals.AdjustmentDays);
    }

    public async Task<IReadOnlyList<VacationEntitlementConfiguration>> ListConfigurationsForPeriodAsync(
        Guid companyId, string countryCode, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.VacationEntitlementConfigurations.AsNoTracking()
            .Where(c => c.CompanyId == companyId
                && c.CountryCode == countryCode
                && c.IsActive
                && c.EffectiveFrom <= to
                && (c.EffectiveTo == null || c.EffectiveTo >= from))
            .OrderBy(c => c.EffectiveFrom)
            .ToListAsync(ct);

    public Task<VacationEntitlementConfiguration?> GetEffectiveConfigurationAsync(Guid companyId, string countryCode, DateOnly forDate, CancellationToken ct) =>
        db.VacationEntitlementConfigurations.AsNoTracking()
            .Where(c => c.CompanyId == companyId 
                && c.CountryCode == countryCode 
                && c.IsActive 
                && c.EffectiveFrom <= forDate 
                && (c.EffectiveTo == null || c.EffectiveTo >= forDate))
            .OrderByDescending(c => c.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

    public Task<PagedResult<VacationEntitlementConfiguration>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.VacationEntitlementConfigurations.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .OrderByDescending(c => c.EffectiveFrom).ThenBy(c => c.Id)
            .ToPagedAsync(page, ct);

    public Task<VacationEntitlementConfiguration?> GetConfigurationByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.VacationEntitlementConfigurations.FirstOrDefaultAsync(c => c.CompanyId == companyId && c.Id == id, ct);

    public async Task AddConfigurationAsync(VacationEntitlementConfiguration config, CancellationToken ct) =>
        await db.VacationEntitlementConfigurations.AddAsync(config, ct);

    public void RemoveConfiguration(VacationEntitlementConfiguration config) =>
        db.VacationEntitlementConfigurations.Remove(config);
}

internal sealed class ExchangeRateRepository(PayrollDbContext db) : IExchangeRateRepository
{
    public Task<ExchangeRate?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.ExchangeRates.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Id == id, ct);

    public Task<PagedResult<ExchangeRate>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct) =>
        db.ExchangeRates.AsNoTracking().Where(r => r.CompanyId == companyId)
            .OrderByDescending(r => r.RateDate).ThenBy(r => r.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(ExchangeRate rate, CancellationToken ct) => await db.ExchangeRates.AddAsync(rate, ct);

    public void Remove(ExchangeRate rate) => db.ExchangeRates.Remove(rate);

    public Task<ExchangeRate?> FindLatestAsync(Guid companyId, string from, string to, DateOnly onOrBefore, CancellationToken ct) =>
        db.ExchangeRates.AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.FromCurrency == from && r.ToCurrency == to && r.RateDate <= onOrBefore)
            .OrderByDescending(r => r.RateDate).ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(ct);
}

internal sealed class PayStubRepository(PayrollDbContext db) : IPayStubRepository
{
    public Task<PayStub?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayStubs.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Id == id, ct);

    public Task<PagedResult<PayStub>> ListByEmployeeAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct) =>
        db.PayStubs.AsNoTracking().Where(s => s.CompanyId == companyId && s.EmployeeId == employeeId)
            .OrderByDescending(s => s.GeneratedAtUtc).ThenBy(s => s.Id).ToPagedAsync(page, ct);

    public async Task AddAsync(PayStub stub, CancellationToken ct) => await db.PayStubs.AddAsync(stub, ct);

    public Task<bool> ExistsAsync(Guid companyId, Guid runId, Guid employeeId, CancellationToken ct) =>
        db.PayStubs.AnyAsync(s => s.CompanyId == companyId && s.PayrollRunId == runId && s.EmployeeId == employeeId, ct);

    public async Task<IReadOnlyList<PayStubLineView>> GetLinesAsync(Guid companyId, Guid runId, Guid employeeId, CancellationToken ct) =>
        await (from l in db.PayrollLines.AsNoTracking()
               join d in db.PayrollItemDefinitions on l.ItemDefinitionId equals d.Id
               where l.CompanyId == companyId && l.PayrollRunId == runId && l.EmployeeId == employeeId
               orderby l.Category, d.Code
               select new PayStubLineView(d.Code, d.Name, l.Category, l.Amount, l.Currency)).ToListAsync(ct);
}

internal sealed class PayrollReportRepository(PayrollDbContext db) : IPayrollReportRepository
{
    public async Task<IReadOnlyList<ReportLineDetail>> GetLineDetailsAsync(
        Guid companyId, Guid periodId, Guid? employeeId, Guid? teamId, bool includeUnfinalized, CancellationToken ct)
    {
        var runId = await db.PayrollRuns.AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.PayrollPeriodId == periodId
                && (includeUnfinalized
                    || r.Status == PayrollRunStatus.Approved
                    || r.Status == PayrollRunStatus.Closed))
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);

        if (runId is null)
        {
            return [];
        }

        var query =
            from l in db.PayrollLines.AsNoTracking()
            join run in db.PayrollRuns.AsNoTracking() on l.PayrollRunId equals run.Id
            join e in db.Employees.AsNoTracking() on l.EmployeeId equals e.Id
            join d in db.PayrollItemDefinitions.AsNoTracking() on l.ItemDefinitionId equals d.Id
            join t0 in db.Teams.AsNoTracking() on e.TeamId equals t0.Id into teams
            from t in teams.DefaultIfEmpty()
            join r0 in db.Representatives.AsNoTracking() on e.RepresentativeId equals r0.Id into reps
            from r in reps.DefaultIfEmpty()
            where l.CompanyId == companyId && l.PayrollRunId == runId.Value
                && (employeeId == null || e.Id == employeeId)
                && (teamId == null || e.TeamId == teamId)
            select new ReportLineDetail(
                e.Id, e.EmployeeNumber, e.FirstName + " " + e.LastName, e.JobTitle,
                e.TeamId, t == null ? null : t.Name,
                e.RepresentativeId, r == null ? null : r.Name,
                d.Code, d.Name, l.Category, d.CalculationMethod, l.Amount, l.Currency,
                run.UsdExchangeRate, run.UsdExchangeRateDate);

        return await query.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ReportLineTotal>> GetLineTotalsAsync(
        Guid companyId, Guid periodId, bool includeUnfinalized, CancellationToken ct)
    {
        var rows = await (from l in db.PayrollLines.AsNoTracking()
                          join r in db.PayrollRuns on l.PayrollRunId equals r.Id
                          join e in db.Employees on l.EmployeeId equals e.Id
                          where l.CompanyId == companyId && r.PayrollPeriodId == periodId
                              && (includeUnfinalized
                                  || r.Status == PayrollRunStatus.Approved
                                  || r.Status == PayrollRunStatus.Closed)
                          group l by new { l.PayrollRunId, e.RepresentativeId, l.Category, r.UsdExchangeRate, r.UsdExchangeRateDate } into g
                          select new
                          {
                              g.Key.PayrollRunId,
                              g.Key.RepresentativeId,
                              g.Key.Category,
                              Total = g.Sum(x => x.Amount),
                              g.Key.UsdExchangeRate,
                              g.Key.UsdExchangeRateDate
                          }).ToListAsync(ct);

        return [.. rows.Select(r => new ReportLineTotal(r.PayrollRunId, r.RepresentativeId, r.Category, r.Total, r.UsdExchangeRate, r.UsdExchangeRateDate))];
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetRepresentativeNamesAsync(Guid companyId, CancellationToken ct) =>
        await db.Representatives.AsNoTracking().Where(r => r.CompanyId == companyId).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
}

internal sealed class AuditEventRepository(PayrollDbContext db) : IAuditEventRepository
{
    public async Task AddAsync(AuditEvent auditEvent, CancellationToken ct) => await db.AuditEvents.AddAsync(auditEvent, ct);

    public Task<AuditEvent?> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.AuditEvents.AsNoTracking().FirstOrDefaultAsync(a => a.CompanyId == companyId && a.Id == id, ct);

    public Task<PagedResult<AuditEvent>> ListAsync(
        Guid companyId, DateTime? from, DateTime? to, string? entityType, PageRequest page, CancellationToken ct)
    {
        var query = db.AuditEvents.AsNoTracking().Where(a => a.CompanyId == companyId);
        if (from is { } f) { var start = f.AsUtc(); query = query.Where(a => a.OccurredAtUtc >= start); }
        if (to is { } t) { var end = t.AsUtc(); query = query.Where(a => a.OccurredAtUtc <= end); }
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
        return query.OrderByDescending(a => a.OccurredAtUtc).ThenBy(a => a.Id).ToPagedAsync(page, ct);
    }
}
