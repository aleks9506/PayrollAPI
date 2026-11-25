using Payroll.Domain.Common;

namespace Payroll.Domain.Entities;

/// <summary>
/// Statutory payroll rule for a country (not owned by any company), such as an employee contribution rate.
/// Rules are effective-dated and versioned; a change is a new version, never an edit of a rate already used.
/// </summary>
public sealed class CountryPayrollRule : Entity
{
    public const string NationalJurisdiction = "NATIONAL";

    /// <summary>ISO 3166-1 alpha-2 code, upper case.</summary>
    public required string CountryCode { get; set; }
    public required string RuleCode { get; set; }
    public string Jurisdiction { get; set; } = NationalJurisdiction;
    public required string ParametersJson { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public int Version { get; init; } = 1;
    public string? SourceReference { get; set; }
    public bool IsActive { get; set; } = true;
    public uint RowVersion { get; set; }

    public bool IsEffectiveOn(DateOnly date) =>
        IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}
