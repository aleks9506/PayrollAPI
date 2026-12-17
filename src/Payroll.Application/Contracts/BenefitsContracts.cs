using System.ComponentModel.DataAnnotations;
using Payroll.Domain.Entities;

namespace Payroll.Application.Contracts;

public sealed record BenefitItemRequest(
    [Required, StringLength(50)] string Code,
    [Required, StringLength(200)] string Name,
    Guid PayrollItemDefinitionId);
public sealed record SetBenefitItemStatusRequest(bool IsActive);
public sealed record BenefitItemDto(Guid Id, string Code, string Name, Guid PayrollItemDefinitionId, bool IsActive);

public sealed record BenefitConfigurationRequest(
    Guid BenefitItemId, BenefitCalculationMethod CalculationMethod, BenefitCalculationBase CalculationBase,
    [Range(0, 1000000000)] decimal Rate, [Range(0, 1000000000)] decimal FixedAmount,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, [Required, StringLength(500)] string SourceReference);
public sealed record BenefitConfigurationDto(
    Guid Id, Guid BenefitItemId, BenefitCalculationMethod CalculationMethod, BenefitCalculationBase CalculationBase,
    decimal Rate, decimal FixedAmount, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string SourceReference, bool IsActive);

public sealed record EmployeeBenefitAssociationRequest(
    Guid EmployeeId, Guid BenefitItemId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record EmployeeBenefitAssociationDto(
    Guid Id, Guid EmployeeId, Guid BenefitItemId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);

public sealed record ArlRiskClassRequest(
    [Required, StringLength(50)] string Code, [Required, StringLength(200)] string Name,
    Guid BenefitItemId, [Range(0, 100)] decimal Rate, [Required, StringLength(500)] string SourceReference);
public sealed record ArlRiskClassDto(Guid Id, string Code, string Name, Guid BenefitItemId, decimal Rate, string SourceReference, bool IsActive);
public sealed record EmployeeArlRiskClassRequest(Guid EmployeeId, Guid ArlRiskClassId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record EmployeeArlRiskClassDto(Guid Id, Guid EmployeeId, Guid ArlRiskClassId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);
