using System.Text.Json;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Calculation;

public sealed record PayrollCalculationInput(
    PayrollRun Run,
    PayrollPeriod Period,
    PayFrequency Frequency,
    string BaseCurrency,
    IReadOnlyList<Employee> Employees,
    IReadOnlyList<PayrollItemDefinition> ItemDefinitions,
    IReadOnlyList<PayrollRule> Rules,
    IReadOnlyList<PayrollAdjustment> Adjustments);

public sealed record PayrollCalculationResult(IReadOnlyList<PayrollLine> Lines, IReadOnlyList<PayrollRule> RulesUsed);

/// <summary>Mutable working state shared by calculation rules, executed in <see cref="IPayrollCalculationRule.Order"/>.</summary>
public sealed class PayrollCalculationContext(PayrollCalculationInput input)
{
    private readonly Dictionary<Guid, PayrollRule> _usedRules = [];

    public PayrollCalculationInput Input { get; } = input;
    public List<PayrollLine> Lines { get; } = [];
    public IReadOnlyCollection<PayrollRule> UsedRules => _usedRules.Values;

    /// <summary>Latest published version of the rule effective at the end of the pay period, or null.</summary>
    public PayrollRule? FindRule(string ruleType)
    {
        var rule = Input.Rules
            .Where(r => r.RuleType == ruleType && r.IsEffectiveOn(Input.Period.EndDate))
            .OrderByDescending(r => r.Version)
            .FirstOrDefault();

        if (rule is not null)
        {
            _usedRules[rule.Id] = rule;
        }

        return rule;
    }

    public PayrollRule RequireRule(string ruleType) =>
        FindRule(ruleType) ?? throw new MissingConfigurationException(
            $"No published payroll rule '{ruleType}' is effective on {Input.Period.EndDate:yyyy-MM-dd}. Configure it with its authoritative source.");

    public void AddLine(Employee employee, PayrollItemDefinition item, decimal amount, decimal? rate = null, decimal? basis = null, string? details = null) =>
        Lines.Add(new PayrollLine
        {
            CompanyId = Input.Run.CompanyId,
            PayrollRunId = Input.Run.Id,
            EmployeeId = employee.Id,
            ItemDefinitionId = item.Id,
            Category = item.Category,
            Rate = rate,
            CalculationBasis = basis,
            Amount = Money.Round(amount),
            Currency = Input.BaseCurrency,
            CalculationDetailsJson = details
        });
}

public static class Money
{
    /// <summary>Amounts are stored with two decimals (numeric(18,2)).</summary>
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public static class RuleParameters
{
    public static decimal GetDecimal(PayrollRule rule, string name)
    {
        using var document = JsonDocument.Parse(rule.ParametersJson);
        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty(name, out var property)
            && property.TryGetDecimal(out var value))
        {
            return value;
        }

        throw new MissingConfigurationException($"Payroll rule '{rule.RuleType}' v{rule.Version} must define a numeric '{name}' parameter.");
    }
}

public interface IPayrollCalculationRule
{
    int Order { get; }
    void Apply(PayrollCalculationContext context);
}

public interface IPayrollCalculator
{
    PayrollCalculationResult Calculate(PayrollCalculationInput input);
}

/// <summary>Runs calculation strategies in order. New payroll behavior is added as a new rule, not by editing this class.</summary>
public sealed class PayrollCalculator(IEnumerable<IPayrollCalculationRule> rules) : IPayrollCalculator
{
    private readonly IReadOnlyList<IPayrollCalculationRule> _rules = [.. rules.OrderBy(r => r.Order)];

    public PayrollCalculationResult Calculate(PayrollCalculationInput input)
    {
        foreach (var employee in input.Employees)
        {
            if (!string.Equals(employee.Currency, input.BaseCurrency, StringComparison.OrdinalIgnoreCase))
            {
                throw new MissingConfigurationException(
                    "An employee salary currency differs from the company base currency; currency conversion for salaries is not configured.");
            }
        }

        var context = new PayrollCalculationContext(input);
        foreach (var rule in _rules)
        {
            rule.Apply(context);
        }

        return new PayrollCalculationResult(context.Lines, [.. context.UsedRules]);
    }
}
