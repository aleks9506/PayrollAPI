using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Application.Calculation;

/// <summary>
/// Base salary for the period. Monthly pays the full base salary; other frequencies require an effective
/// 'PeriodSalaryFactor.{Frequency}' rule with a 'factor' parameter so no divisor is hard-coded.
/// </summary>
public sealed class BaseSalaryRule : IPayrollCalculationRule
{
    public int Order => 10;

    public void Apply(PayrollCalculationContext context)
    {
        var items = context.Input.ItemDefinitions.Where(i => i.CalculationMethod == CalculationMethod.BaseSalary).ToList();
        if (items.Count == 0)
        {
            return;
        }

        decimal factor = 1m;
        if (context.Input.Frequency != PayFrequency.Monthly)
        {
            factor = RuleParameters.GetDecimal(context.RequireRule($"PeriodSalaryFactor.{context.Input.Frequency}"), "factor");
        }

        foreach (var item in items)
        {
            foreach (var employee in context.Input.Employees)
            {
                context.AddLine(employee, item, employee.BaseSalary * factor, factor, employee.BaseSalary);
            }
        }
    }
}

/// <summary>Applies the period's manual adjustments (fixed-amount items) for employees included in the run.</summary>
public sealed class AdjustmentRule : IPayrollCalculationRule
{
    public int Order => 20;

    public void Apply(PayrollCalculationContext context)
    {
        var employees = context.Input.Employees.ToDictionary(e => e.Id);
        var definitions = context.Input.ItemDefinitions.ToDictionary(d => d.Id);

        foreach (var adjustment in context.Input.Adjustments)
        {
            if (!employees.TryGetValue(adjustment.EmployeeId, out var employee))
            {
                continue;
            }

            if (!definitions.TryGetValue(adjustment.ItemDefinitionId, out var item))
            {
                throw new MissingConfigurationException("An adjustment references an item definition that is not effective for the period.");
            }

            context.AddLine(employee, item, adjustment.Amount, details: $"{{\"adjustmentId\":\"{adjustment.Id}\"}}");
        }
    }
}

/// <summary>
/// Percentage items: amount = gross earnings x 'rate' from the published rule whose type equals the item code.
/// Rates come only from configuration; none are hard-coded.
/// </summary>
public sealed class RulePercentageRule : IPayrollCalculationRule
{
    public int Order => 30;

    public void Apply(PayrollCalculationContext context)
    {
        var items = context.Input.ItemDefinitions.Where(i => i.CalculationMethod == CalculationMethod.RulePercentage).ToList();
        if (items.Count == 0)
        {
            return;
        }

        var grossByEmployee = context.Lines
            .Where(l => l.Category == PayrollItemCategory.Earning)
            .GroupBy(l => l.EmployeeId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

        foreach (var item in items)
        {
            var rate = RuleParameters.GetDecimal(context.RequireRule(item.Code), "rate");
            foreach (var employee in context.Input.Employees)
            {
                var basis = grossByEmployee.GetValueOrDefault(employee.Id);
                context.AddLine(employee, item, basis * rate, rate, basis);
            }
        }
    }
}
