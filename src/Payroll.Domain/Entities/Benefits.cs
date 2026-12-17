using Payroll.Domain.Common;

namespace Payroll.Domain.Entities;

public enum BenefitCalculationMethod
{
    PercentageOfBase,
    FixedAmount
}

public enum BenefitCalculationBase
{
    BaseSalary,
    GrossEarnings
}

public sealed class BenefitItem : CompanyEntity
{
    public required string Code { get; init; }
    public required string Name { get; set; }
    public Guid PayrollItemDefinitionId { get; init; }
    public bool IsActive { get; private set; } = true;
    public uint RowVersion { get; set; }
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}

public sealed class BenefitConfiguration : CompanyEntity
{
    public Guid BenefitItemId { get; private set; }
    public BenefitCalculationMethod CalculationMethod { get; private set; }
    public BenefitCalculationBase CalculationBase { get; private set; }
    public decimal Rate { get; private set; }
    public decimal FixedAmount { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public string SourceReference { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public uint RowVersion { get; set; }
    public void Deactivate() => IsActive = false;
    public void Update(BenefitItem item, BenefitCalculationMethod method, BenefitCalculationBase basis, decimal rate, decimal fixedAmount, DateOnly from, DateOnly? to, string source)
    {
        BenefitItemId = item.Id; CalculationMethod = method; CalculationBase = basis; Rate = rate; FixedAmount = fixedAmount;
        EffectiveFrom = from; EffectiveTo = to; SourceReference = source;
    }
    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}

public sealed class EmployeeBenefitAssociation : CompanyEntity
{
    public Guid EmployeeId { get; private set; }
    public Guid BenefitItemId { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public bool IsActive { get; private set; } = true;
    public void Update(Guid employeeId, Guid benefitItemId, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        EmployeeId = employeeId;
        BenefitItemId = benefitItemId;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
    }
    public void Deactivate() => IsActive = false;
    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}

/// <summary>Catalog data only. No Colombian ARL rates are seeded by the application.</summary>
public sealed class ArlRiskClass : CompanyEntity
{
    public required string Code { get; init; }
    public required string Name { get; set; }
    public Guid BenefitItemId { get; init; }
    public decimal Rate { get; init; }
    public required string SourceReference { get; init; }
    public bool IsActive { get; private set; } = true;
    public void Deactivate() => IsActive = false;
}

public sealed class EmployeeArlRiskClass : CompanyEntity
{
    public Guid EmployeeId { get; init; }
    public Guid ArlRiskClassId { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public bool IsActive { get; private set; } = true;
    public void Deactivate() => IsActive = false;
    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}
