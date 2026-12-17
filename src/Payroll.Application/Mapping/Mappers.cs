using Payroll.Application.Contracts;
using Payroll.Domain.Entities;

namespace Payroll.Application.Mapping;

public static class Mappers
{
    public static CompanyDto ToDto(this Company c) =>
        new(c.Id, c.LegalName, c.TaxId, c.CountryCode, c.BaseCurrency, c.TimeZone, c.IsActive, c.CreatedAtUtc);

    public static MembershipDto ToDto(this CompanyMembership m, string userDisplayName, string userEmail) =>
        new(m.Id, m.CompanyId, m.UserId, userDisplayName, userEmail, m.Role, m.IsActive);

    public static TeamDto ToDto(this Team t) => new(t.Id, t.Name, t.IsActive);

    public static RepresentativeDto ToDto(this Representative r) => new(r.Id, r.TeamId, r.Name, r.Code, r.IsActive);

    public static DepartmentDto ToDto(this Department d) => new(d.Id, d.Name, d.Description, d.IsActive);

    public static PayScheduleDto ToDto(this PaySchedule s) => new(s.Id, s.Name, s.Frequency, s.PayDayRule, s.IsActive);

    public static EmployeePayScheduleDto ToDto(this EmployeePaySchedule a) =>
        new(a.Id, a.EmployeeId, a.PayScheduleId, a.EffectiveFrom, a.EffectiveTo);

    public static EmployeeDto ToDto(this Employee e) => new(
        e.Id, e.EmployeeNumber, e.FirstName, e.LastName, e.Email, e.JobTitle, e.DepartmentId,
        e.Department?.Name, e.TeamId, e.RepresentativeId,
        e.HireDate, e.EndDate, e.EmploymentStatus, e.PayType, e.BaseSalary, e.Currency, e.WorkModality, e.EmployerProvidesTransport);

    public static PayrollPeriodDto ToDto(this PayrollPeriod p) =>
        new(p.Id, p.PayScheduleId, p.StartDate, p.EndDate, p.PayDate, p.Status);

    public static PayrollItemDefinitionDto ToDto(this PayrollItemDefinition d) => new(
        d.Id, d.Code, d.Name, d.Category, d.CalculationMethod, d.Payer, d.IsTaxable, d.EffectiveFrom, d.EffectiveTo, d.IsActive);

    public static PayrollRuleDto ToDto(this PayrollRule r) => new(
        r.Id, r.CountryCode, r.RuleType, r.ParametersJson, r.EffectiveFrom, r.EffectiveTo, r.SourceReference, r.Version, r.IsDraft, r.IsActive);

    public static PayrollAdjustmentDto ToDto(this PayrollAdjustment a) => new(
        a.Id, a.EmployeeId, a.PayrollPeriodId, a.ItemDefinitionId, a.Amount, a.Reason, a.CreatedBy, a.CreatedAtUtc, a.IsCancelled,
        a.Source, a.EventDate, a.BasisAmount, a.Divisor, a.Rate, a.RuleVersion);

    public static PublicHolidayDto ToDto(this PublicHoliday h) => new(h.Id, h.CountryCode, h.Date, h.Name, h.SourceReference, h.IsActive);

    public static PayrollRunDto ToDto(this PayrollRun r) => new(
        r.Id, r.PayrollPeriodId, r.RunNumber, r.Status, r.CreatedBy, r.CreatedAtUtc, r.CalculatedAtUtc, r.ApprovedAtUtc,
        r.ClosedAtUtc, r.UsdExchangeRate, r.UsdExchangeRateDate);

    public static PayrollLineDto ToDto(this PayrollLine l) => new(
        l.Id, l.EmployeeId, l.ItemDefinitionId, l.Category, l.Quantity, l.Rate, l.CalculationBasis, l.Amount, l.Currency,
        l.CalculationDetailsJson);

    public static ApprovalDto ToDto(this Approval a) => new(a.Id, a.PayrollRunId, a.ApproverUserId, a.Decision, a.Comment, a.DecidedAtUtc);

    public static VacationBalanceDto ToDto(this VacationBalance b) =>
        new(b.EmployeeId, b.AsOfDate, b.AccruedDays, b.UsedDays, b.AvailableDays);

    public static VacationTransactionDto ToDto(this VacationTransaction t) =>
        new(t.Id, t.EmployeeId, t.Type, t.Days, t.Date, t.PayrollRunId, t.Reason);

    public static VacationEntitlementConfigurationDto ToDto(this VacationEntitlementConfiguration c) =>
        new(c.Id, c.CountryCode, c.EntitlementDays, c.Unit, c.EffectiveFrom, c.EffectiveTo, c.IsActive, c.CreatedAtUtc);

    public static ExchangeRateDto ToDto(this ExchangeRate r) => new(r.Id, r.FromCurrency, r.ToCurrency, r.Rate, r.RateDate, r.Source);

    public static PayStubDto ToDto(this PayStub s) => new(s.Id, s.PayrollRunId, s.EmployeeId, s.GeneratedAtUtc);

    public static AuditEventDto ToDto(this AuditEvent a) =>
        new(a.Id, a.ActorUserId, a.Action, a.EntityType, a.EntityId, a.OccurredAtUtc, a.MetadataJson);
}
