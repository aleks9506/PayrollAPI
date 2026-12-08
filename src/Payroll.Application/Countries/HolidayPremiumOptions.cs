namespace Payroll.Application.Countries;

/// <summary>
/// Colombia holiday premium parameters (<c>BaseSalary / Divisor x Rate</c>), bound from the "HolidayPremium" configuration section.
/// There are no defaults: missing or non-positive values block the workflow. Each adjustment stores the values it used.
/// </summary>
public sealed class HolidayPremiumOptions
{
    public const string SectionName = "HolidayPremium";

    public decimal Divisor { get; set; }
    public decimal Rate { get; set; }
}
