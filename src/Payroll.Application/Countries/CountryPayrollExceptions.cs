using Payroll.Domain.Common;

namespace Payroll.Application.Countries;

/// <summary>Raised for invalid payroll input (negative amounts, wrong input type, deductions exceeding earnings).</summary>
public sealed class PayrollInputException(string message) : DomainException(message);

/// <summary>Raised when no calculator is registered for a country code.</summary>
public sealed class UnsupportedCountryException(string countryCode, IEnumerable<string> supported)
    : DomainException($"Payroll calculation is not supported for country '{countryCode}'. Supported countries: {string.Join(", ", supported)}.");

/// <summary>Raised when two calculators claim the same country; this is a composition error, not a user error.</summary>
public sealed class DuplicateCountryCalculatorException(string countryCode, IEnumerable<string> calculatorTypes)
    : InvalidOperationException($"More than one payroll calculator is registered for country '{countryCode}': {string.Join(", ", calculatorTypes)}.");
