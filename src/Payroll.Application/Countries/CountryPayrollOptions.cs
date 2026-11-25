namespace Payroll.Application.Countries;

/// <summary>Per-country currency and rounding. Defaults live in the country's options class; hosts may override them via configuration.</summary>
public abstract class CountryPayrollOptions(string countryCode, string currency, int currencyDecimals)
{
    /// <summary>ISO 3166-1 alpha-2 code.</summary>
    public string CountryCode { get; } = countryCode;

    /// <summary>ISO 4217 code.</summary>
    public string Currency { get; set; } = currency;

    /// <summary>Decimal places of the currency (for example 0 for COP, 2 for USD).</summary>
    public int CurrencyDecimals { get; set; } = currencyDecimals;

    public MidpointRounding Rounding { get; set; } = MidpointRounding.AwayFromZero;
}

public sealed class ColombiaPayrollOptions() : CountryPayrollOptions("CO", "COP", 0);

public sealed class EcuadorPayrollOptions() : CountryPayrollOptions("EC", "USD", 2);
