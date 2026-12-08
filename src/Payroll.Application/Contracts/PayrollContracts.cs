using System.ComponentModel.DataAnnotations;
using Payroll.Domain.Enums;

namespace Payroll.Application.Contracts;

public sealed record PayrollPeriodRequest(Guid PayScheduleId, DateOnly StartDate, DateOnly EndDate, DateOnly PayDate);

public sealed record PayrollPeriodDto(
    Guid Id, Guid PayScheduleId, DateOnly StartDate, DateOnly EndDate, DateOnly PayDate, PayrollPeriodStatus Status);

public sealed record PayrollItemDefinitionRequest(
    [Required, StringLength(50)] string Code,
    [Required, StringLength(200)] string Name,
    PayrollItemCategory Category,
    CalculationMethod CalculationMethod,
    PayerType Payer,
    bool? IsTaxable,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record PayrollItemDefinitionDto(
    Guid Id,
    string Code,
    string Name,
    PayrollItemCategory Category,
    CalculationMethod CalculationMethod,
    PayerType Payer,
    bool? IsTaxable,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    bool IsActive);

public sealed record PayrollRuleRequest(
    [Required, StringLength(100)] string RuleType,
    [Required] string ParametersJson,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    [StringLength(500)] string? SourceReference);

public sealed record PayrollRuleDto(
    Guid Id,
    string CountryCode,
    string RuleType,
    string ParametersJson,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? SourceReference,
    int Version,
    bool IsDraft,
    bool IsActive);

public sealed record PayrollAdjustmentRequest(
    Guid EmployeeId, Guid PayrollPeriodId, Guid ItemDefinitionId, decimal Amount, [Required, StringLength(500)] string Reason);

public sealed record PayrollAdjustmentDto(
    Guid Id, Guid EmployeeId, Guid PayrollPeriodId, Guid ItemDefinitionId, decimal Amount, string Reason,
    Guid CreatedBy, DateTime CreatedAtUtc, bool IsCancelled,
    string? Source = null, DateOnly? EventDate = null, decimal? BasisAmount = null, decimal? Divisor = null,
    decimal? Rate = null, int? RuleVersion = null);

public sealed record CommissionRequest(
    Guid EmployeeId, Guid PayrollPeriodId, DateOnly CommissionDate, decimal Amount, [StringLength(500)] string? Reason);

public sealed record HolidayPremiumRequest(
    Guid EmployeeId, Guid PayrollPeriodId, DateOnly HolidayDate, [StringLength(500)] string? Reason);

public sealed record PublicHolidayRequest(
    DateOnly Date, [Required, StringLength(200)] string Name, [Required, StringLength(500)] string SourceReference);

public sealed record PublicHolidayDto(
    Guid Id, string CountryCode, DateOnly Date, string Name, string SourceReference, bool IsActive);

public sealed record CreatePayrollRunRequest(Guid PayrollPeriodId);

public sealed record PayrollRunDto(
    Guid Id,
    Guid PayrollPeriodId,
    int RunNumber,
    PayrollRunStatus Status,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    DateTime? CalculatedAtUtc,
    DateTime? ApprovedAtUtc,
    DateTime? ClosedAtUtc,
    decimal? UsdExchangeRate,
    DateOnly? UsdExchangeRateDate);

public sealed record PayrollLineDto(
    Guid Id, Guid EmployeeId, Guid ItemDefinitionId, PayrollItemCategory Category, decimal? Quantity, decimal? Rate,
    decimal? CalculationBasis, decimal Amount, string Currency, string? CalculationDetailsJson);

public sealed record ApprovalCommandRequest([StringLength(1000)] string? Comment);

public sealed record ApprovalDto(Guid Id, Guid PayrollRunId, Guid ApproverUserId, ApprovalDecision Decision, string? Comment, DateTime DecidedAtUtc);
