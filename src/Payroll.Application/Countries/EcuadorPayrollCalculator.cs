using Microsoft.Extensions.Options;

namespace Payroll.Application.Countries;

public static class EcuadorRuleCodes
{
    public const string IessEmployee = "EC.IESS_EMPLOYEE";
}

/// <summary>Contribution-base categories a company classifies its earning pay items against.</summary>
public static class EcuadorBaseCategories
{
    public const string Iess = "EC.IESS_BASE";
}

/// <summary>
/// Ecuador: employee IESS contribution from an effective-dated rule. Income-tax withholding is accepted as an input
/// amount and reported as its own deduction; computing it is an unresolved requirement.
/// </summary>
public sealed class EcuadorPayrollCalculator(IOptions<EcuadorPayrollOptions> options, ICountryPayrollRulesProvider rules)
    : CountryPayrollCalculator<EcuadorPayrollInput>(options.Value, rules)
{
    public const string IessEmployeeCode = "IESS_EMPLOYEE";
    public const string IncomeTaxWithholdingCode = "INCOME_TAX_WITHHOLDING";

    public override StatutoryProfile Profile { get; } = new(
        [EcuadorRuleCodes.IessEmployee],
        [EcuadorBaseCategories.Iess],
        [IessEmployeeCode],
        []);

    protected override EcuadorPayrollInput CreateTypedInput(DateOnly effectiveDate, decimal totalEarnings, IReadOnlyDictionary<string, decimal> contributionBases) =>
        new(effectiveDate, totalEarnings, ContributionBase: 0) { ContributionBases = contributionBases };

    protected override IReadOnlyList<string> GetWarnings(EcuadorPayrollInput input) =>
        input.IncomeTaxWithholding > 0
            ? []
            : [$"{IncomeTaxWithholdingCode} was not applied: no withholding amount was supplied and its calculation is an unresolved requirement."];

    protected override void Validate(EcuadorPayrollInput input) =>
        RequireNonNegative(input.IncomeTaxWithholding, nameof(input.IncomeTaxWithholding));

    protected override async Task<IReadOnlyList<PayrollDeduction>> CalculateEmployeeDeductionsAsync(EcuadorPayrollInput input, CancellationToken ct)
    {
        var deductions = new List<PayrollDeduction>
        {
            await RateDeductionAsync(IessEmployeeCode, "Employee IESS contribution", EcuadorRuleCodes.IessEmployee, input.ContributionBaseFor(EcuadorBaseCategories.Iess), input.EffectiveDate, ct)
        };

        if (input.IncomeTaxWithholding > 0)
        {
            deductions.Add(new PayrollDeduction(IncomeTaxWithholdingCode, "Income-tax withholding (supplied)", input.Salary + input.OtherEarnings, null, input.IncomeTaxWithholding));
        }

        return deductions;
    }
}
