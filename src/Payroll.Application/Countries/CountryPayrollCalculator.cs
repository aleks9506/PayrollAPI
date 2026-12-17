using Payroll.Domain.Common;

namespace Payroll.Application.Countries;

/// <summary>
/// Template for a country calculator. It owns everything that is the same in every country (validation, rounding,
/// earnings, deduction aggregation, result creation) and knows nothing about any country. A country supplies only
/// its own deductions and validation through the protected hooks.
/// </summary>
/// <remarks>
/// Rounding: every deduction amount is rounded to the currency precision (<see cref="CountryPayrollOptions.Rounding"/>)
/// before aggregation, so totals always equal the sum of the itemized amounts shown to the user.
/// </remarks>
public abstract class CountryPayrollCalculator<TInput> : IPayrollCalculator
    where TInput : PayrollInput
{
    public const string OtherDeductionsCode = "OTHER_EMPLOYEE_DEDUCTIONS";

    private readonly CountryPayrollOptions _options;

    protected CountryPayrollCalculator(CountryPayrollOptions options, ICountryPayrollRulesProvider rules)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(rules);

        if (options.CountryCode.Length != 2 || options.Currency.Length != 3 || options.CurrencyDecimals is < 0 or > 6)
        {
            throw new InvalidOperationException($"Payroll options for '{options.CountryCode}' are invalid: use an ISO country code, an ISO currency code and 0-6 currency decimals.");
        }

        _options = options;
        Rules = rules;
    }

    protected ICountryPayrollRulesProvider Rules { get; }

    public string CountryCode => _options.CountryCode;

    public string Currency => _options.Currency;

    public abstract StatutoryProfile Profile { get; }

    public PayrollInput CreateInput(DateOnly effectiveDate, decimal totalEarnings, IReadOnlyDictionary<string, decimal> contributionBases) =>
        CreateTypedInput(effectiveDate, totalEarnings, contributionBases);

    /// <summary>Creates the country's input from run data; the bases are keyed by <see cref="StatutoryProfile.ContributionBaseCategories"/>.</summary>
    protected abstract TInput CreateTypedInput(DateOnly effectiveDate, decimal totalEarnings, IReadOnlyDictionary<string, decimal> contributionBases);

    /// <summary>Items the calculator did not evaluate and that need a human decision; surfaced in the result, never hidden.</summary>
    protected virtual IReadOnlyList<string> GetWarnings(TInput input) => [];

    public async Task<PayrollResult> CalculateAsync(PayrollInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input is not TInput typed)
        {
            throw new PayrollInputException($"The {CountryCode} calculator requires {typeof(TInput).Name} but received {input.GetType().Name}.");
        }

        ValidateCommon(typed);
        Validate(typed);

        var totalEarnings = Round(typed.Salary + typed.OtherEarnings);

        var deductions = new List<PayrollDeduction>();
        foreach (var deduction in await CalculateEmployeeDeductionsAsync(typed, ct))
        {
            deductions.Add(deduction with { Amount = Round(deduction.Amount) });
        }

        if (typed.OtherEmployeeDeductions > 0)
        {
            deductions.Add(new PayrollDeduction(OtherDeductionsCode, "Other employee deductions", typed.OtherEmployeeDeductions, null, Round(typed.OtherEmployeeDeductions)));
        }

        var totalDeductions = deductions.Sum(d => d.Amount);
        var netPay = totalEarnings - totalDeductions;
        if (netPay < 0)
        {
            throw new PayrollInputException($"Employee deductions ({totalDeductions}) exceed total earnings ({totalEarnings}).");
        }

        var employer = new List<EmployerContribution>();
        foreach (var contribution in await CalculateEmployerContributionsAsync(typed, ct))
        {
            employer.Add(contribution with { Amount = Round(contribution.Amount) });
        }

        return new PayrollResult(
            CountryCode,
            _options.Currency,
            typed.EffectiveDate,
            totalEarnings,
            deductions,
            totalDeductions,
            netPay,
            employer,
            employer.Sum(c => c.Amount),
            GetWarnings(typed));
    }

    /// <summary>Country-specific input checks, run after the common checks.</summary>
    protected virtual void Validate(TInput input)
    {
    }

    /// <summary>Employee statutory deductions for the country. Amounts are rounded by the base class.</summary>
    protected abstract Task<IReadOnlyList<PayrollDeduction>> CalculateEmployeeDeductionsAsync(TInput input, CancellationToken ct);

    /// <summary>Employer-paid costs, reported separately; they never reduce net pay. None by default.</summary>
    protected virtual Task<IReadOnlyList<EmployerContribution>> CalculateEmployerContributionsAsync(TInput input, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmployerContribution>>([]);

    protected decimal Round(decimal value) => Math.Round(value, _options.CurrencyDecimals, _options.Rounding);

    /// <summary>Builds a deduction of <c>basis x rate</c> from an effective-dated rule; fails if no rule applies on the input date.</summary>
    protected async Task<PayrollDeduction> RateDeductionAsync(
        string code, string description, string ruleCode, decimal basis, DateOnly effectiveDate, CancellationToken ct)
    {
        var rule = await Rules.RequireRuleAsync(CountryCode, ruleCode, effectiveDate, ct);
        var rate = rule.GetRequired(CountryRule.RateParameter);
        if (rate is < 0 or > 1)
        {
            throw new MissingConfigurationException($"Country rule '{rule.RuleCode}' v{rule.Version} has a rate outside 0-1; rates are fractions (0.04 = 4%).");
        }

        return new PayrollDeduction(code, description, basis, rate, basis * rate, rule.Version, rule.SourceReference);
    }

    protected async Task<EmployerContribution> RateContributionAsync(
        string code, string description, string ruleCode, decimal basis, DateOnly effectiveDate, CancellationToken ct)
    {
        var rule = await Rules.RequireRuleAsync(CountryCode, ruleCode, effectiveDate, ct);
        var rate = rule.GetRequired(CountryRule.RateParameter);
        if (rate is < 0 or > 1)
        {
            throw new MissingConfigurationException($"Country rule '{rule.RuleCode}' has a rate outside 0-1; rates are fractions (0.04 = 4%).");
        }

        return new EmployerContribution(code, description, basis, rate, basis * rate, rule.Version, rule.SourceReference);
    }

    private static void ValidateCommon(PayrollInput input)
    {
        if (input.EffectiveDate == default)
        {
            throw new PayrollInputException("EffectiveDate is required.");
        }

        RequireNonNegative(input.Salary, nameof(input.Salary));
        RequireNonNegative(input.ContributionBase, nameof(input.ContributionBase));
        RequireNonNegative(input.OtherEarnings, nameof(input.OtherEarnings));
        RequireNonNegative(input.OtherEmployeeDeductions, nameof(input.OtherEmployeeDeductions));
        foreach (var (category, value) in input.ContributionBases)
        {
            RequireNonNegative(value, $"ContributionBases[{category}]");
        }
    }

    protected static void RequireNonNegative(decimal value, string name)
    {
        if (value < 0)
        {
            throw new PayrollInputException($"{name} cannot be negative.");
        }
    }
}
