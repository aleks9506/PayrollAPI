namespace Payroll.Application.Countries;

public interface IPayrollCalculator
{
    /// <summary>ISO 3166-1 alpha-2 code this calculator serves; exactly one calculator may serve a country.</summary>
    string CountryCode { get; }

    /// <summary>ISO 4217 currency of the amounts this calculator returns.</summary>
    string Currency { get; }

    StatutoryProfile Profile { get; }

    /// <summary>Builds this country's input type from run data, so callers never branch on the country.</summary>
    PayrollInput CreateInput(DateOnly effectiveDate, decimal totalEarnings, IReadOnlyDictionary<string, decimal> contributionBases);

    Task<PayrollResult> CalculateAsync(PayrollInput input, CancellationToken ct);
}

public interface IPayrollCalculatorResolver
{
    IReadOnlyCollection<string> SupportedCountries { get; }

    /// <exception cref="UnsupportedCountryException">No calculator is registered for the country.</exception>
    IPayrollCalculator Resolve(string countryCode);
}

/// <summary>Selects a calculator by ISO country code from every registered <see cref="IPayrollCalculator"/>; no per-country branching.</summary>
public sealed class PayrollCalculatorResolver : IPayrollCalculatorResolver
{
    private readonly Dictionary<string, IPayrollCalculator> _calculators;

    public PayrollCalculatorResolver(IEnumerable<IPayrollCalculator> calculators)
    {
        var duplicates = calculators
            .GroupBy(c => Normalize(c.CountryCode))
            .Where(g => g.Count() > 1)
            .ToList();

        if (duplicates.Count > 0)
        {
            var first = duplicates[0];
            throw new DuplicateCountryCalculatorException(first.Key, first.Select(c => c.GetType().FullName ?? c.GetType().Name));
        }

        _calculators = calculators.ToDictionary(c => Normalize(c.CountryCode), StringComparer.Ordinal);
    }

    public IReadOnlyCollection<string> SupportedCountries => [.. _calculators.Keys.Order()];

    public IPayrollCalculator Resolve(string countryCode)
    {
        var normalized = Normalize(countryCode);
        return _calculators.TryGetValue(normalized, out var calculator)
            ? calculator
            : throw new UnsupportedCountryException(string.IsNullOrWhiteSpace(countryCode) ? "(empty)" : countryCode, SupportedCountries);
    }

    private static string Normalize(string? countryCode) => countryCode?.Trim().ToUpperInvariant() ?? string.Empty;
}
