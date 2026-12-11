using Payroll.Domain.Entities;
using Payroll.Domain.Common;

namespace Payroll.Application.Services;

public static class VacationAccrualCalculator
{
    public static decimal Calculate(
        DateOnly serviceStart,
        DateOnly asOfDate,
        IReadOnlyList<VacationEntitlementConfiguration> configurations)
    {
        if (asOfDate <= serviceStart)
        {
            return 0m;
        }

        var total = 0m;
        for (var periodStart = serviceStart; periodStart < asOfDate; periodStart = periodStart.AddMonths(1))
        {
            var periodEnd = DateOnly.FromDayNumber(Math.Min(
                periodStart.AddMonths(1).DayNumber, asOfDate.DayNumber));
            var serviceMonthDays = periodStart.AddMonths(1).DayNumber - periodStart.DayNumber;

            for (var date = periodStart; date < periodEnd; date = date.AddDays(1))
            {
                var configuration = configurations
                    .Where(c => c.IsActive
                        && c.EffectiveFrom <= date
                        && (c.EffectiveTo is null || c.EffectiveTo >= date))
                    .OrderByDescending(c => c.EffectiveFrom)
                    .FirstOrDefault()
                    ?? throw new MissingConfigurationException(
                        $"No vacation entitlement configuration is effective on {date:yyyy-MM-dd}.");

                total += configuration.EntitlementDays / 12m / serviceMonthDays;
            }
        }

        return decimal.Round(total, 8, MidpointRounding.AwayFromZero);
    }
}
