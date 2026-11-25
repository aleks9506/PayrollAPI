using System.Text.Json;
using Payroll.Application.Abstractions;
using Payroll.Application.Contracts;
using Payroll.Application.Countries;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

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
    IStatutoryConfigurationRepository statutory) : IStatutoryReadinessService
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
            if (await countryRules.FindRuleAsync(country, ruleCode, date, CountryPayrollRule.NationalJurisdiction, ct) is null)
            {
                issues.Add($"No active country rule '{ruleCode}' is effective on {date:yyyy-MM-dd}.");
            }
        }

        var items = await definitions.ListEffectiveAsync(company.Id, date, ct);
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

        var classifications = await statutory.ListEffectiveClassificationsAsync(company.Id, country, date, ct);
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
    IPayrollCalculatorResolver resolver) : IStatutoryPayrollEngine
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
        if (configuration is null || !configuration.AppliesOn(period.EndDate))
        {
            return null;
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
            rulesUsed.Add(await countryRules.RequireRuleAsync(
                company.CountryCode,
                ruleCode,
                date,
                ct));
        }
        var classifications = await statutory.ListEffectiveClassificationsAsync(company.Id, company.CountryCode, date, ct);
        var statutoryItems = definitions
            .Where(d => d.CalculationMethod == CalculationMethod.CountryStatutory)
            .ToDictionary(d => d.Code, StringComparer.OrdinalIgnoreCase);

        var statutoryLines = new List<PayrollLine>();
        var warnings = new List<string>();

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
            configurationId = configuration.Id,
            effectiveFrom = configuration.EffectiveFrom,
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
