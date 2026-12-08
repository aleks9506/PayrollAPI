namespace Payroll.Application.Countries;

/// <summary>Represents a public holiday with its date, name, and type.</summary>
public sealed record HolidayInfo(DateOnly Date, string Name, HolidayInfoType Type);

public enum HolidayInfoType { National, Religious, Civic, Transfer }

/// <summary>
/// Abstraction for retrieving official public holidays by country and year.
/// Implementations encapsulate external holiday data sources and apply country-specific rules.
/// </summary>
public interface IHolidayCalendarProvider
{
    /// <summary>Checks whether a specific date is an official public holiday in the given country.</summary>
    bool IsHoliday(DateOnly date, string countryCode);

    /// <summary>Returns all official public holidays for the given year and country.</summary>
    IReadOnlyList<HolidayInfo> GetHolidaysForYear(int year, string countryCode);

    /// <summary>Returns all official public holidays for the given month and year in the country.</summary>
    IReadOnlyList<HolidayInfo> GetHolidaysForMonth(int year, int month, string countryCode);
}
