using System.Text.Json;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Countries;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Application.Options;
using Microsoft.Extensions.Options;

namespace Payroll.Application.Services;

public interface IStatutoryReadinessService
{
    /// <summary>Lists everything missing for statutory payroll on <paramref name="date"/>; an empty list means ready.</summary>
    Task<StatutoryReadinessDto> EvaluateAsync(Company company, DateOnly date, CancellationToken ct);
}

public sealed class StatutoryReadinessService(
    IPayrollCalculatorResolver resolver,
    ICountryPayrollRulesProvider countryRules,
    IPayrollItemDefinitionRepository definitions,
    IStatutoryConfigurationRepository statutory,
    IOptions<StatutoryPayrollOptions> options) : IStatutoryReadinessService
{
    public async Task<StatutoryReadinessDto> EvaluateAsync(Company company, DateOnly date, CancellationToken ct)
    {
        var country = company.CountryCode;
        var issues = new List<string>();

        IPayrollCalculator calculator;
        try
        {
            calculator = resolver.Resolve(country);
        }
        catch (UnsupportedCountryException ex)
        {
            return new StatutoryReadinessDto(country, date, false, [ex.Message]);
        }

        if (!string.Equals(calculator.Currency, company.BaseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"The {country} calculator returns {calculator.Currency} but the company base currency is {company.BaseCurrency}.");
        }

        var profile = calculator.Profile;
        foreach (var ruleCode in profile.RequiredRuleCodes)
        {
            var rule = await countryRules.FindRuleAsync(country, ruleCode, date, CountryPayrollRule.NationalJurisdiction, ct);
            if (rule is null && options.Value.AllowDevelopmentFallbacks)
            {
                rule = await countryRules.FindLatestRuleAsync(country, ruleCode, CountryPayrollRule.NationalJurisdiction, ct);
            }

            if (rule is null)
            {
                issues.Add($"No active country rule '{ruleCode}' is effective on {date:yyyy-MM-dd}.");
            }
        }

        var items = await definitions.ListEffectiveAsync(company.Id, date, ct);
        if (options.Value.AllowDevelopmentFallbacks)
        {
            items = MergeItems(items, (await definitions.ListAsync(company.Id, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items, date);
        }
        foreach (var code in profile.RequiredDeductionCodes)
        {
            var hasItem = items.Any(i => i.CalculationMethod == CalculationMethod.CountryStatutory
                && i.Category == PayrollItemCategory.Deduction
                && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
            if (!hasItem)
            {
                issues.Add($"No effective CountryStatutory deduction pay item with code '{code}' exists on {date:yyyy-MM-dd}.");
            }
        }

        foreach (var code in profile.RequiredEmployerContributionCodes)
        {
            var hasItem = items.Any(i => i.CalculationMethod == CalculationMethod.CountryStatutory
                && i.Category == PayrollItemCategory.EmployerContribution
                && i.Payer is PayerType.Employer or PayerType.Both
                && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
            if (!hasItem)
            {
                issues.Add($"No effective CountryStatutory employer-contribution pay item with code '{code}' exists on {date:yyyy-MM-dd}.");
            }
        }

        var classifications = await statutory.ListEffectiveClassificationsAsync(company.Id, country, date, ct);
        if (options.Value.AllowDevelopmentFallbacks)
        {
            classifications = MergeClassifications(
                classifications,
                (await statutory.ListClassificationsAsync(company.Id, country, null, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items,
                date);
        }
        foreach (var item in items.Where(i => i.Category == PayrollItemCategory.Earning).OrderBy(i => i.Code))
        {
            foreach (var category in profile.ContributionBaseCategories)
            {
                if (!classifications.Any(c => c.ItemDefinitionId == item.Id && c.BaseCategory == category))
                {
                    issues.Add($"Earning item '{item.Code}' has no '{category}' classification effective on {date:yyyy-MM-dd}.");
                }
            }
        }

        return new StatutoryReadinessDto(country, date, issues.Count == 0, issues);
    }

    private static IReadOnlyList<PayrollItemDefinition> MergeItems(
        IReadOnlyList<PayrollItemDefinition> effective,
        IReadOnlyList<PayrollItemDefinition> all,
        DateOnly date)
    {
        return [.. effective.Concat(all)
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Where(i => i.EffectiveFrom <= date).OrderByDescending(i => i.EffectiveFrom).FirstOrDefault()
                ?? x.OrderBy(i => i.EffectiveFrom).First())];
    }

    private static IReadOnlyList<PayItemContributionBaseClassification> MergeClassifications(
        IReadOnlyList<PayItemContributionBaseClassification> effective,
        IReadOnlyList<PayItemContributionBaseClassification> all,
        DateOnly date)
    {
        return [.. effective.Concat(all)
            .GroupBy(x => (x.ItemDefinitionId, x.BaseCategory))
            .Select(x => x.Where(c => c.EffectiveFrom <= date).OrderByDescending(c => c.EffectiveFrom).FirstOrDefault()
                ?? x.OrderBy(c => c.EffectiveFrom).First())];
    }
}

public sealed record StatutoryCalculation(
    IReadOnlyList<PayrollLine> Lines,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<CountryRule> RulesUsed,
    object Snapshot);

public interface IStatutoryPayrollEngine
{
    /// <summary>Returns null when the company has not enabled statutory payroll for the period, leaving the run unchanged.</summary>
    Task<StatutoryCalculation?> CalculateAsync(
        Company company,
        PayrollRun run,
        PayrollPeriod period,
        IReadOnlyList<Employee> employees,
        IReadOnlyList<PayrollItemDefinition> definitions,
        IReadOnlyList<PayrollLine> lines,
        CancellationToken ct);
}

/// <summary>
/// Adds statutory lines produced by the company's country calculator. Country behavior stays in the calculators;
/// this class only maps pay-item classifications to contribution bases and results to payroll lines. Anything missing blocks
/// the calculation: a statutory deduction is never silently omitted.
/// </summary>
public sealed class StatutoryPayrollEngine(
    IStatutoryConfigurationRepository statutory,
    IStatutoryReadinessService readiness,
    ICountryPayrollRulesProvider countryRules,
    IPayrollCalculatorResolver resolver,
    IPayrollItemDefinitionRepository allDefinitions,
    IOptions<StatutoryPayrollOptions> options) : IStatutoryPayrollEngine
{
    public async Task<StatutoryCalculation?> CalculateAsync(
        Company company,
        PayrollRun run,
        PayrollPeriod period,
        IReadOnlyList<Employee> employees,
        IReadOnlyList<PayrollItemDefinition> definitions,
        IReadOnlyList<PayrollLine> lines,
        CancellationToken ct)
    {
        var configuration = await statutory.GetAsync(company.Id, company.CountryCode, ct);
        var useFallbacks = options.Value.AllowDevelopmentFallbacks;
        var warnings = new List<string>();
        if (configuration is null || !configuration.AppliesOn(period.EndDate))
        {
            if (!useFallbacks) return null;
            warnings.Add($"Development fallback: statutory enablement was not effective for {period.EndDate:yyyy-MM-dd}.");
        }

        var date = period.EndDate;
        var check = await readiness.EvaluateAsync(company, date, ct);
        if (!check.IsReady)
        {
            throw new MissingConfigurationException(
                $"Statutory payroll is enabled for {company.CountryCode} but is not fully configured: {string.Join(" ", check.Issues)}");
        }

        var calculator = resolver.Resolve(company.CountryCode);
        var rulesUsed = new List<CountryRule>();
        foreach (var ruleCode in calculator.Profile.RequiredRuleCodes)
        {
            var rule = await countryRules.FindRuleAsync(company.CountryCode, ruleCode, date, CountryPayrollRule.NationalJurisdiction, ct);
            if (rule is null && useFallbacks)
            {
                rule = await countryRules.FindLatestRuleAsync(company.CountryCode, ruleCode, CountryPayrollRule.NationalJurisdiction, ct);
                if (rule is not null)
                {
                    warnings.Add($"Development fallback: rule '{ruleCode}' from {rule.EffectiveFrom:yyyy-MM-dd} was used for {date:yyyy-MM-dd}.");
                }
            }
            rulesUsed.Add(rule ?? throw new MissingConfigurationException(
                $"No active payroll rule '{ruleCode}' ({company.CountryCode}) is effective on {date:yyyy-MM-dd}."));
        }
        var classifications = await statutory.ListEffectiveClassificationsAsync(company.Id, company.CountryCode, date, ct);
        if (useFallbacks)
        {
            var allClassifications = (await statutory.ListClassificationsAsync(
                company.Id, company.CountryCode, null, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items;
            var mergedClassifications = MergeClassifications(classifications, allClassifications, date);
            if (mergedClassifications.Count > classifications.Count
                || mergedClassifications.Any(c => c.EffectiveFrom > date))
            {
                warnings.Add($"Development fallback: historical contribution-base classifications were used for {date:yyyy-MM-dd}.");
            }
            classifications = mergedClassifications;
        }
        var statutoryItems = definitions
            .Where(d => d.CalculationMethod == CalculationMethod.CountryStatutory)
            .ToDictionary(d => d.Code, StringComparer.OrdinalIgnoreCase);
        if (useFallbacks)
        {
            var allItems = (await allDefinitions.ListAsync(company.Id, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items;
            var fallbackItemUsed = false;
            foreach (var item in allItems
                .Where(d => d.CalculationMethod == CalculationMethod.CountryStatutory)
                .GroupBy(d => d.Code, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.Where(d => d.EffectiveFrom <= date).OrderByDescending(d => d.EffectiveFrom).FirstOrDefault()
                    ?? g.OrderBy(d => d.EffectiveFrom).First()))
            {
                if (!statutoryItems.ContainsKey(item.Code))
                {
                    statutoryItems[item.Code] = item;
                    fallbackItemUsed = true;
                }
            }
            if (fallbackItemUsed)
            {
                warnings.Add("Development fallback: historical company statutory pay items were used regardless of effective date.");
            }
        }

        var statutoryLines = new List<PayrollLine>();

        foreach (var employee in employees)
        {
            var earnings = lines.Where(l => l.EmployeeId == employee.Id && l.Category == PayrollItemCategory.Earning).ToList();
            var bases = calculator.Profile.ContributionBaseCategories.ToDictionary(
                category => category,
                category => earnings
                    .Where(l => classifications.Any(c => c.ItemDefinitionId == l.ItemDefinitionId && c.BaseCategory == category && c.IsIncluded))
                    .Sum(l => l.Amount));

            var input = calculator.CreateInput(date, earnings.Sum(l => l.Amount), bases);
            var result = await calculator.CalculateAsync(input, ct);
            warnings.AddRange(result.Warnings ?? []);

            foreach (var deduction in result.EmployeeDeductions)
            {
                statutoryLines.Add(ToLine(run, employee, Require(statutoryItems, deduction.Code, PayrollItemCategory.Deduction),
                    deduction.Amount, deduction.Rate, deduction.Basis, result, deduction.Code, deduction.RuleVersion, deduction.SourceReference));
            }

            foreach (var contribution in result.EmployerContributions)
            {
                statutoryLines.Add(ToLine(run, employee, Require(statutoryItems, contribution.Code, PayrollItemCategory.EmployerContribution),
                    contribution.Amount, contribution.Rate, contribution.Basis, result, contribution.Code, contribution.RuleVersion, contribution.SourceReference));
            }
        }

        var snapshot = new
        {
            countryCode = company.CountryCode,
            configurationId = configuration?.Id,
            effectiveFrom = configuration?.EffectiveFrom,
            rules = rulesUsed.Select(r => new
            {
                r.Id,
                r.RuleCode,
                r.Jurisdiction,
                r.Version,
                r.EffectiveFrom,
                r.EffectiveTo,
                r.SourceReference,
                parameters = r.Parameters
            }),
            classifications = classifications.Select(c => new { c.Id, c.ItemDefinitionId, c.BaseCategory, c.IsIncluded, c.EffectiveFrom, c.EffectiveTo, c.SourceReference }),
            warnings = warnings.Distinct().ToList()
        };

        return new StatutoryCalculation(statutoryLines, [.. warnings.Distinct()], rulesUsed, snapshot);
    }

    private static IReadOnlyList<PayItemContributionBaseClassification> MergeClassifications(
        IReadOnlyList<PayItemContributionBaseClassification> effective,
        IReadOnlyList<PayItemContributionBaseClassification> all,
        DateOnly date) =>
        [.. effective.Concat(all)
            .GroupBy(x => (x.ItemDefinitionId, x.BaseCategory))
            .Select(x => x.Where(c => c.EffectiveFrom <= date).OrderByDescending(c => c.EffectiveFrom).FirstOrDefault()
                ?? x.OrderBy(c => c.EffectiveFrom).First())];

    private static PayrollItemDefinition Require(Dictionary<string, PayrollItemDefinition> items, string code, PayrollItemCategory category) =>
        items.TryGetValue(code, out var item) && item.Category == category
            ? item
            : throw new MissingConfigurationException(
                $"The country calculator produced '{code}' but no effective CountryStatutory pay item with that code and category {category} exists. Statutory amounts are never omitted.");

    private static PayrollLine ToLine(
        PayrollRun run, Employee employee, PayrollItemDefinition item, decimal amount, decimal? rate, decimal basis,
        PayrollResult result, string code, int? ruleVersion, string? sourceReference) =>
        new()
        {
            CompanyId = run.CompanyId,
            PayrollRunId = run.Id,
            EmployeeId = employee.Id,
            ItemDefinitionId = item.Id,
            Category = item.Category,
            Rate = rate,
            CalculationBasis = basis,
            // Already rounded by the country calculator to the country's currency precision.
            Amount = amount,
            Currency = result.Currency,
            CalculationDetailsJson = JsonSerializer.Serialize(new
            {
                statutory = true,
                result.CountryCode,
                code,
                ruleVersion,
                sourceReference,
                result.EffectiveDate
            })
        };
}
