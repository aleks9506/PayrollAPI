using Microsoft.Extensions.Options;

namespace Payroll.Application.Countries;

public static class ColombiaRuleCodes
{
    public const string HealthEmployee = "CO.HEALTH_EMPLOYEE";
    public const string HealthEmployer = "CO.HEALTH_EMPLOYER";
    public const string PensionEmployee = "CO.PENSION_EMPLOYEE";
    public const string PensionEmployer = "CO.PENSION_EMPLOYER";
    public const string PensionSolidarityEmployee = "CO.PENSION_SOLIDARITY_EMPLOYEE";

    /// <summary>
    /// Public-holiday premium: base salary / 'divisor' x 'rate'. Both parameters come from the effective-dated rule;
    /// the seeded values are a user-provided business rule that still needs payroll-specialist validation.
    /// </summary>
}

/// <summary>Pay-item codes of the dedicated adjustment workflows. They are provisioned per company on first use.</summary>
public static class AdjustmentItemCodes
{
    public const string Commission = "COMMISSION";
    public const string CommissionName = "Comisiones";
    public const string HolidayPremium = "CO.HOLYDAYS";
    public const string HolidayPremiumName = "Prima por día festivo";
}

/// <summary>Contribution-base categories a company classifies its earning pay items against.</summary>
public static class ColombiaBaseCategories
{
    public const string Health = "CO.HEALTH_BASE";
    public const string Pension = "CO.PENSION_BASE";
}

/// <summary>Deduction codes; a company needs a CountryStatutory pay item with the same Code to receive the line.</summary>
public static class ColombiaDeductionCodes
{
    public const string Health = "HEALTH_EMPLOYEE";
    public const string Pension = "PENSION_EMPLOYEE";
    public const string PensionSolidarity = "PENSION_SOLIDARITY_EMPLOYEE";
}

public static class ColombiaEmployerContributionCodes
{
    public const string Health = "HEALTH_EMPLOYER";
    public const string Pension = "PENSION_EMPLOYER";
}

/// <summary>
/// Colombia: employee health and pension contributions on the contribution base, plus the pension solidarity
/// contribution as a separate deduction when applicable. All rates come from effective-dated country rules.
/// </summary>
public sealed class ColombiaPayrollCalculator(IOptions<ColombiaPayrollOptions> options, ICountryPayrollRulesProvider rules)
    : CountryPayrollCalculator<ColombiaPayrollInput>(options.Value, rules)
{
    public override StatutoryProfile Profile { get; } = new(
        [
            ColombiaRuleCodes.HealthEmployee,
            ColombiaRuleCodes.PensionEmployee,
            ColombiaRuleCodes.HealthEmployer,
            ColombiaRuleCodes.PensionEmployer
        ],
        [ColombiaBaseCategories.Health, ColombiaBaseCategories.Pension],
        [ColombiaDeductionCodes.Health, ColombiaDeductionCodes.Pension],
        [ColombiaEmployerContributionCodes.Health, ColombiaEmployerContributionCodes.Pension]);

    protected override ColombiaPayrollInput CreateTypedInput(DateOnly effectiveDate, decimal totalEarnings, IReadOnlyDictionary<string, decimal> contributionBases) =>
        new(effectiveDate, totalEarnings, ContributionBase: 0) { ContributionBases = contributionBases };

    protected override IReadOnlyList<string> GetWarnings(ColombiaPayrollInput input) =>
        input.PensionSolidarityApplicable
            ? []
            : [$"{ColombiaDeductionCodes.PensionSolidarity} was not applied: its eligibility test is an unresolved requirement to confirm with a payroll specialist."];

    protected override async Task<IReadOnlyList<PayrollDeduction>> CalculateEmployeeDeductionsAsync(ColombiaPayrollInput input, CancellationToken ct)
    {
        var pensionBase = input.ContributionBaseFor(ColombiaBaseCategories.Pension);
        var deductions = new List<PayrollDeduction>
        {
            await RateDeductionAsync(ColombiaDeductionCodes.Health, "Employee health contribution", ColombiaRuleCodes.HealthEmployee, input.ContributionBaseFor(ColombiaBaseCategories.Health), input.EffectiveDate, ct),
            await RateDeductionAsync(ColombiaDeductionCodes.Pension, "Employee pension contribution", ColombiaRuleCodes.PensionEmployee, pensionBase, input.EffectiveDate, ct)
        };

        if (input.PensionSolidarityApplicable)
        {
            deductions.Add(await RateDeductionAsync(
                ColombiaDeductionCodes.PensionSolidarity, "Pension solidarity contribution", ColombiaRuleCodes.PensionSolidarityEmployee, pensionBase, input.EffectiveDate, ct));
        }

        return deductions;
    }

    protected override async Task<IReadOnlyList<EmployerContribution>> CalculateEmployerContributionsAsync(
        ColombiaPayrollInput input,
        CancellationToken ct)
    {
        var healthBase = input.ContributionBaseFor(ColombiaBaseCategories.Health);
        var pensionBase = input.ContributionBaseFor(ColombiaBaseCategories.Pension);

        return
        [
            await RateContributionAsync(
                ColombiaEmployerContributionCodes.Health,
                "Employer health contribution",
                ColombiaRuleCodes.HealthEmployer,
                healthBase,
                input.EffectiveDate,
                ct),
            await RateContributionAsync(
                ColombiaEmployerContributionCodes.Pension,
                "Employer pension contribution",
                ColombiaRuleCodes.PensionEmployer,
                pensionBase,
                input.EffectiveDate,
                ct)
        ];
    }
}
