using Payroll.Domain.Common;
using Payroll.Domain.Entities;

namespace Payroll.Application.Countries;

/// <summary>Effective-dated statutory rule as seen by calculators (no persistence types).</summary>
public sealed record CountryRule(
    Guid Id,
    string CountryCode,
    string RuleCode,
    string Jurisdiction,
    int Version,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? SourceReference,
    IReadOnlyDictionary<string, decimal> Parameters)
{
    public const string RateParameter = "rate";

    public decimal GetRequired(string name) =>
        Parameters.TryGetValue(name, out var value)
            ? value
            : throw new MissingConfigurationException($"Country rule '{RuleCode}' v{Version} must define a numeric '{name}' parameter.");
}

public interface ICountryPayrollRulesProvider
{
    /// <summary>
    /// Returns the highest active version effective on <paramref name="effectiveDate"/>, or null.
    /// Implementations must never fall back to a rule from another date.
    /// </summary>
    Task<CountryRule?> FindRuleAsync(string countryCode, string ruleCode, DateOnly effectiveDate, string jurisdiction, CancellationToken ct);
    Task<CountryRule?> FindLatestRuleAsync(string countryCode, string ruleCode, string jurisdiction, CancellationToken ct);
}

public static class CountryPayrollRulesProviderExtensions
{
    public static async Task<CountryRule> RequireRuleAsync(
        this ICountryPayrollRulesProvider provider,
        string countryCode,
        string ruleCode,
        DateOnly effectiveDate,
        CancellationToken ct,
        string jurisdiction = CountryPayrollRule.NationalJurisdiction) =>
        await provider.FindRuleAsync(countryCode, ruleCode, effectiveDate, jurisdiction, ct)
        ?? throw new MissingConfigurationException(
            $"No active payroll rule '{ruleCode}' ({countryCode}, {jurisdiction}) is effective on {effectiveDate:yyyy-MM-dd}. " +
            "Rules are never carried over from another date; configure the rule with its authoritative source.");
}
