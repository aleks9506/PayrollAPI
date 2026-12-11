using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Application.Services;
using Xunit;

namespace Payroll.Application.Tests.Vacation;

public sealed class VacationAccrualCalculatorTests
{
    [Fact]
    public void Fifteen_days_produces_one_point_twenty_five_days_per_completed_service_month()
    {
        var result = VacationAccrualCalculator.Calculate(
            new DateOnly(2026, 1, 15),
            new DateOnly(2026, 2, 15),
            [Configuration(15m, new DateOnly(2026, 1, 1))]);

        Assert.Equal(1.25m, result);
    }

    [Fact]
    public void Partial_service_month_is_prorated_without_awarding_a_full_month()
    {
        var result = VacationAccrualCalculator.Calculate(
            new DateOnly(2026, 1, 15),
            new DateOnly(2026, 1, 30),
            [Configuration(15m, new DateOnly(2026, 1, 1))]);

        Assert.Equal(decimal.Round(15m / 12m * 15m / 31m, 8, MidpointRounding.AwayFromZero), result);
    }

    [Fact]
    public void Anniversary_boundary_adds_the_completed_month_but_not_before_it()
    {
        var config = Configuration(15m, new DateOnly(2026, 1, 1));

        Assert.Equal(0m, VacationAccrualCalculator.Calculate(
            new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 15), [config]));
        Assert.Equal(1.25m, VacationAccrualCalculator.Calculate(
            new DateOnly(2026, 1, 15), new DateOnly(2026, 2, 15), [config]));
    }

    [Fact]
    public void Effective_policy_change_applies_only_from_its_effective_date()
    {
        var result = VacationAccrualCalculator.Calculate(
            new DateOnly(2026, 1, 15),
            new DateOnly(2026, 2, 15),
            [
                Configuration(15m, new DateOnly(2026, 1, 1)),
                Configuration(20m, new DateOnly(2026, 2, 1))
            ]);

        var expected = decimal.Round(
            15m / 12m * 17m / 31m
            + 20m / 12m * 14m / 31m,
            8,
            MidpointRounding.AwayFromZero);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Missing_configuration_is_explicit()
    {
        Assert.Throws<MissingConfigurationException>(() =>
            VacationAccrualCalculator.Calculate(
                new DateOnly(2026, 1, 15),
                new DateOnly(2026, 2, 15),
                []));
    }

    private static VacationEntitlementConfiguration Configuration(decimal days, DateOnly effectiveFrom) =>
        new()
        {
            CountryCode = "CO",
            EntitlementDays = days,
            Unit = "working_days",
            EffectiveFrom = effectiveFrom,
            CompanyId = Guid.NewGuid()
        };
}
