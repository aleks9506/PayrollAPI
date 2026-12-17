using System.ComponentModel.DataAnnotations;

namespace Payroll.Web.Api;

public sealed record AllowanceConfigurationRequest(
    AllowanceType Type,
    [Range(0, 1e15)] decimal MonthlyAmount,
    [Range(0, 1e15)] decimal MinimumWage,
    [Required, StringLength(3, MinimumLength = 3)] string Currency,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    [StringLength(500)] string? SourceReference);

public sealed record AllowanceConfigurationDto(Guid Id, AllowanceType Type, decimal MonthlyAmount, decimal MinimumWage,
    string Currency, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? SourceReference, bool IsActive);

public sealed record EmployeeAllowanceEligibilityDto(Guid EmployeeId, WorkModality WorkModality, AllowanceType? AllowanceType,
    bool Eligible, decimal Amount, string Reason);
