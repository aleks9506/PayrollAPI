using Payroll.Domain.Common;

namespace Payroll.Domain.Entities;

/// <summary>
/// Explicit opt-in to statutory (country) payroll for one company and country. Without an enabled row a company's
/// runs are calculated exactly as before. Enabling is an authorized, audited decision, never an implicit default.
/// </summary>
public sealed class CompanyStatutoryConfiguration : CompanyEntity
{
    public required string CountryCode { get; init; }
    public bool IsEnabled { get; private set; }
    /// <summary>Periods ending before this date are not calculated with statutory rules.</summary>
    public DateOnly EffectiveFrom { get; private set; }
    public Guid? EnabledByUserId { get; private set; }
    public DateTime? EnabledAtUtc { get; private set; }
    public Guid? DisabledByUserId { get; private set; }
    public DateTime? DisabledAtUtc { get; private set; }
    public uint RowVersion { get; set; }

    public void Enable(Guid userId, DateOnly effectiveFrom, DateTime nowUtc)
    {
        IsEnabled = true;
        EffectiveFrom = effectiveFrom;
        EnabledByUserId = userId;
        EnabledAtUtc = nowUtc;
        DisabledByUserId = null;
        DisabledAtUtc = null;
    }

    public void Disable(Guid userId, DateTime nowUtc)
    {
        IsEnabled = false;
        DisabledByUserId = userId;
        DisabledAtUtc = nowUtc;
    }

    public bool AppliesOn(DateOnly date) => IsEnabled && EffectiveFrom <= date;
}

/// <summary>
/// States whether an earning pay item counts toward one country-specific contribution base (for example a health
/// or pension base) during an effective-dated window. The decision is explicit in both directions: an item with no
/// classification blocks statutory calculation instead of being assumed in or out. A source reference is mandatory
/// so every classification can be traced to an authoritative payroll-specialist decision.
/// </summary>
public sealed class PayItemContributionBaseClassification : CompanyEntity
{
    public Guid ItemDefinitionId { get; init; }
    public required string CountryCode { get; init; }
    public required string BaseCategory { get; init; }
    public bool IsIncluded { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public required string SourceReference { get; init; }
    public bool IsActive { get; private set; } = true;

    public void Deactivate() => IsActive = false;

    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}
