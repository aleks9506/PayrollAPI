namespace Payroll.Application.Countries;

/// <summary>
/// Inputs shared by every country. <see cref="ContributionBase"/> is deliberately separate from earnings:
/// social-security bases can differ from gross pay (caps, exclusions), so they are never assumed equal.
/// </summary>
public abstract record PayrollInput(
    DateOnly EffectiveDate,
    decimal Salary,
    decimal ContributionBase,
    decimal OtherEarnings,
    decimal OtherEmployeeDeductions)
{
    private static readonly IReadOnlyDictionary<string, decimal> NoBases = new Dictionary<string, decimal>();

    /// <summary>
    /// Contribution bases by country-specific category (for example separate health and pension bases). When empty the
    /// single <see cref="ContributionBase"/> supplied by the caller is used; when present, every category a calculator
    /// needs must be listed, otherwise the calculation fails instead of assuming a value.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> ContributionBases { get; init; } = NoBases;

    public decimal ContributionBaseFor(string category)
    {
        if (ContributionBases.Count == 0)
        {
            return ContributionBase;
        }

        return ContributionBases.TryGetValue(category, out var value)
            ? value
            : throw new PayrollInputException($"No contribution base was supplied for category '{category}'.");
    }
}

/// <param name="PensionSolidarityApplicable">
/// Whether the pension solidarity contribution applies. The eligibility test (threshold) is an unresolved requirement
/// to confirm with a payroll specialist, so the caller states it explicitly.
/// </param>
public sealed record ColombiaPayrollInput(
    DateOnly EffectiveDate,
    decimal Salary,
    decimal ContributionBase,
    decimal OtherEarnings = 0,
    decimal OtherEmployeeDeductions = 0,
    bool PensionSolidarityApplicable = false)
    : PayrollInput(EffectiveDate, Salary, ContributionBase, OtherEarnings, OtherEmployeeDeductions);

/// <param name="IncomeTaxWithholding">Employee income-tax withholding supplied by the caller; the calculation of it is not implemented.</param>
public sealed record EcuadorPayrollInput(
    DateOnly EffectiveDate,
    decimal Salary,
    decimal ContributionBase,
    decimal OtherEarnings = 0,
    decimal OtherEmployeeDeductions = 0,
    decimal IncomeTaxWithholding = 0)
    : PayrollInput(EffectiveDate, Salary, ContributionBase, OtherEarnings, OtherEmployeeDeductions);

/// <summary>One auditable employee deduction. <see cref="RuleVersion"/> and <see cref="SourceReference"/> are null for caller-supplied amounts.</summary>
public sealed record PayrollDeduction(
    string Code,
    string Description,
    decimal Basis,
    decimal? Rate,
    decimal Amount,
    int? RuleVersion = null,
    string? SourceReference = null);

/// <summary>Employer-paid cost. Never part of employee deductions or net pay.</summary>
public sealed record EmployerContribution(
    string Code,
    string Description,
    decimal Basis,
    decimal? Rate,
    decimal Amount,
    int? RuleVersion = null,
    string? SourceReference = null);

public sealed record PayrollResult(
    string CountryCode,
    string Currency,
    DateOnly EffectiveDate,
    decimal TotalEarnings,
    IReadOnlyList<PayrollDeduction> EmployeeDeductions,
    decimal TotalDeductions,
    decimal NetPay,
    IReadOnlyList<EmployerContribution> EmployerContributions,
    decimal TotalEmployerCost,
    IReadOnlyList<string>? Warnings = null);

/// <summary>
/// What a country needs before statutory payroll can run: effective-dated rule codes, contribution-base categories
/// (each pay item must be classified for each) and the deduction codes that must exist as company pay items.
/// </summary>
public sealed record StatutoryProfile(
    IReadOnlyCollection<string> RequiredRuleCodes,
    IReadOnlyCollection<string> ContributionBaseCategories,
    IReadOnlyCollection<string> RequiredDeductionCodes,
    IReadOnlyCollection<string> RequiredEmployerContributionCodes);
