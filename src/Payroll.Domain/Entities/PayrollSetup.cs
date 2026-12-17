using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

public sealed class PayrollPeriod : CompanyEntity
{
    public Guid PayScheduleId { get; init; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public DateOnly PayDate { get; private set; }
    public PayrollPeriodStatus Status { get; private set; } = PayrollPeriodStatus.Open;
    public uint RowVersion { get; set; }

    public static PayrollPeriod Create(Guid companyId, Guid payScheduleId, DateOnly start, DateOnly end, DateOnly payDate)
    {
        var period = new PayrollPeriod { CompanyId = companyId, PayScheduleId = payScheduleId };
        period.SetDates(start, end, payDate);
        return period;
    }

    public void SetDates(DateOnly start, DateOnly end, DateOnly payDate)
    {
        EnsureOpen("update");
        if (end < start)
        {
            throw new DomainException("A pay period cannot end before it starts.");
        }

        StartDate = start;
        EndDate = end;
        PayDate = payDate;
    }

    public void Cancel()
    {
        EnsureOpen("cancel");
        Status = PayrollPeriodStatus.Cancelled;
    }

    private void EnsureOpen(string action)
    {
        if (Status != PayrollPeriodStatus.Open)
        {
            throw new InvalidStateTransitionException(nameof(PayrollPeriod), Status.ToString(), action);
        }
    }
}

public sealed class PayrollItemDefinition : CompanyEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public PayrollItemCategory Category { get; set; }
    public CalculationMethod CalculationMethod { get; set; }
    public PayerType Payer { get; set; }
    public bool? IsTaxable { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}

public sealed class AllowanceConfiguration : CompanyEntity
{
    public AllowanceType Type { get; set; }
    public decimal MonthlyAmount { get; set; }
    public decimal MinimumWage { get; set; }
    public string Currency { get; set; } = "COP";
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string? SourceReference { get; set; }
    public bool IsActive { get; private set; } = true;

    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);

    public void Deactivate() => IsActive = false;
}

public sealed class PayrollRule : CompanyEntity
{
    public string CountryCode { get; set; } = "CO";
    public required string RuleType { get; set; }
    public required string ParametersJson { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string? SourceReference { get; set; }
    public int Version { get; init; } = 1;
    /// <summary>Drafts are editable and ignored by calculations until published.</summary>
    public bool IsDraft { get; private set; } = true;
    public bool IsActive { get; private set; } = true;
    public uint RowVersion { get; set; }

    public void Publish()
    {
        if (!IsDraft)
        {
            throw new DomainException("Only a draft rule version can be published.");
        }

        IsDraft = false;
    }

    public void Deactivate() => IsActive = false;

    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && !IsDraft && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}

public sealed class PayrollAdjustment : CompanyEntity
{
    public Guid EmployeeId { get; init; }
    public Guid PayrollPeriodId { get; init; }
    public Guid ItemDefinitionId { get; set; }
    public decimal Amount { get; set; }
    public required string Reason { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public bool IsCancelled { get; private set; }
    public uint RowVersion { get; set; }

    /// <summary>Dedicated workflow that created the adjustment (see <see cref="AdjustmentSources"/>); null for a generic adjustment.</summary>
    public string? Source { get; init; }

    /// <summary>Commission date or public-holiday date the adjustment relates to.</summary>
    public DateOnly? EventDate { get; set; }

    /// <summary>Calculation inputs preserved for audit when the amount is derived (holiday premium); null otherwise.</summary>
    public decimal? BasisAmount { get; init; }
    public decimal? Divisor { get; init; }
    public decimal? Rate { get; init; }
    public int? RuleVersion { get; init; }

    public bool IsManaged => Source is not null;

    public void Cancel() => IsCancelled = true;
}

public static class AdjustmentSources
{
    public const string Commission = "Commission";
    public const string HolidayPremium = "HolidayPremium";
}

/// <summary>Official public holiday configured for a company's country. Dates are data, never hard-coded.</summary>
public sealed class PublicHoliday : CompanyEntity
{
    public required string CountryCode { get; init; }
    public DateOnly Date { get; init; }
    public required string Name { get; set; }
    public required string SourceReference { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public bool IsActive { get; private set; } = true;

    public void Deactivate() => IsActive = false;
}
