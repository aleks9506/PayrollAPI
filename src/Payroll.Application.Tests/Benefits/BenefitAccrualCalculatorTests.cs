using Payroll.Application.Abstractions;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Xunit;

namespace Payroll.Application.Tests.Benefits;

public sealed class BenefitAccrualCalculatorTests
{
    [Fact]
    public void Percentage_uses_selected_base_and_rounds_away_from_zero()
    {
        var result = new BenefitAccrualCalculator().Calculate(new(
            Guid.NewGuid(), 1000.005m, 1200.005m, 8.3333m, 0m,
            BenefitCalculationMethod.PercentageOfBase, BenefitCalculationBase.GrossEarnings));

        Assert.Equal(100.00m, result);
    }

    [Fact]
    public void Fixed_amount_does_not_depend_on_earnings()
    {
        var result = new BenefitAccrualCalculator().Calculate(new(
            Guid.NewGuid(), 0m, 999999m, 0m, 123.456m,
            BenefitCalculationMethod.FixedAmount, BenefitCalculationBase.BaseSalary));

        Assert.Equal(123.46m, result);
    }

    [Fact]
    public void Monthly_service_bonus_uses_base_salary_divided_by_twelve()
    {
        var result = new BenefitAccrualCalculator().Calculate(new(
            Guid.NewGuid(), 1200000m, 2500000m, 100m / 12m, 0m,
            BenefitCalculationMethod.PercentageOfBase, BenefitCalculationBase.BaseSalary));

        Assert.Equal(100000m, result);
    }
}
