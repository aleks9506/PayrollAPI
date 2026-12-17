using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Countries;

namespace Payroll.Infrastructure.Persistence.Repositories;

internal sealed class CountryPayrollRulesProvider(PayrollDbContext db) : ICountryPayrollRulesProvider
{
    public async Task<CountryRule?> FindRuleAsync(string countryCode, string ruleCode, DateOnly effectiveDate, string jurisdiction, CancellationToken ct)
    {
        var country = countryCode.Trim().ToUpperInvariant();

        // Exact-date match only: an expired or future rule is never used as a fallback. Overlaps resolve to the highest version.
        var rule = await db.CountryPayrollRules.AsNoTracking()
            .Where(r => r.CountryCode == country
                && r.RuleCode == ruleCode
                && r.Jurisdiction == jurisdiction
                && r.IsActive
                && r.EffectiveFrom <= effectiveDate
                && (r.EffectiveTo == null || r.EffectiveTo >= effectiveDate))
            .OrderByDescending(r => r.Version)
            .FirstOrDefaultAsync(ct);

        return rule is null
            ? null
            : new CountryRule(rule.Id, rule.CountryCode, rule.RuleCode, rule.Jurisdiction, rule.Version, rule.EffectiveFrom, rule.EffectiveTo, rule.SourceReference, ParseParameters(rule.ParametersJson));
    }

    public async Task<CountryRule?> FindLatestRuleAsync(string countryCode, string ruleCode, string jurisdiction, CancellationToken ct)
    {
        var country = countryCode.Trim().ToUpperInvariant();
        var rule = await db.CountryPayrollRules.AsNoTracking()
            .Where(r => r.CountryCode == country
                && r.RuleCode == ruleCode
                && r.Jurisdiction == jurisdiction
                && r.IsActive)
            .OrderByDescending(r => r.EffectiveFrom)
            .ThenByDescending(r => r.Version)
            .FirstOrDefaultAsync(ct);

        return rule is null
            ? null
            : new CountryRule(rule.Id, rule.CountryCode, rule.RuleCode, rule.Jurisdiction, rule.Version, rule.EffectiveFrom, rule.EffectiveTo, rule.SourceReference, ParseParameters(rule.ParametersJson));
    }

    private static Dictionary<string, decimal> ParseParameters(string json)
    {
        var parameters = new Dictionary<string, decimal>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDecimal(out var value))
                {
                    parameters[property.Name] = value;
                }
            }
        }

        return parameters;
    }
}
