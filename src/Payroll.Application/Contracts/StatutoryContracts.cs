using System.ComponentModel.DataAnnotations;

namespace Payroll.Application.Contracts;

public sealed record StatutoryConfigurationDto(
    string CountryCode,
    bool IsEnabled,
    DateOnly? EffectiveFrom,
    Guid? EnabledByUserId,
    DateTime? EnabledAtUtc,
    Guid? DisabledByUserId,
    DateTime? DisabledAtUtc);

public sealed record EnableStatutoryPayrollRequest(DateOnly EffectiveFrom);

public sealed record StatutoryReadinessDto(string CountryCode, DateOnly AsOf, bool IsReady, IReadOnlyList<string> Issues);

public sealed record ContributionBaseClassificationRequest(
    Guid ItemDefinitionId,
    [Required, StringLength(100)] string BaseCategory,
    bool IsIncluded,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    [Required, StringLength(500)] string SourceReference);

public sealed record ContributionBaseClassificationDto(
    Guid Id,
    Guid ItemDefinitionId,
    string CountryCode,
    string BaseCategory,
    bool IsIncluded,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string SourceReference,
    bool IsActive);
