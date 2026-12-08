using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Holidays;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.Payroll)]
public sealed class IndexModel(IPayrollSetupApi setup, IPeopleApi people) : PayrollPageModel
{
    private const string TimeZoneId = "America/Bogota";

    [BindProperty(SupportsGet = true)] public DateOnly? Date { get; set; }

    public HolidayPremiumRequest Premium { get; private set; } = new(Guid.Empty, Guid.Empty, default, null);
    public PublicHolidayRequest NewHoliday { get; private set; } = new(default, "", "");

    public DateOnly Today { get; private set; }
    public DateOnly MonthStart { get; private set; }
    public IReadOnlyList<PublicHolidayDto> Holidays { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Employees { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);
    public string MonthTitle => MonthStart.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("es-CO"));
    public PublicHolidayDto? Selected => Date is { } d ? Holidays.FirstOrDefault(h => h.Date == d) : null;

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostPremiumAsync([Bind(Prefix = nameof(Premium))] HolidayPremiumRequest premium)
    {
        Premium = premium;
        Date = premium.HolidayDate;
        if (ModelState.IsValid && await TryAsync(() => setup.CreateHolidayPremiumAsync(premium, Ct), nameof(Premium)))
        {
            Success = "Holiday premium added to the payroll period.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAddHolidayAsync([Bind(Prefix = nameof(NewHoliday))] PublicHolidayRequest newHoliday)
    {
        NewHoliday = newHoliday;
        if (ModelState.IsValid && await TryAsync(() => setup.CreateHolidayAsync(newHoliday, Ct), nameof(NewHoliday)))
        {
            Success = "Holiday saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveHolidayAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteHolidayAsync(id, Ct), "Holiday removed.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSyncCalendarAsync()
    {
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId); }
        catch (TimeZoneNotFoundException) { zone = TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, TimeSpan.FromHours(-5), TimeZoneId, TimeZoneId); }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        if (ModelState.IsValid && await TryAsync(() => setup.SyncCalendarAsync(monthStart.Year, monthStart.Month, Ct), ""))
        {
            Success = "Colombian public holidays synced from the calendar.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public bool IsHoliday(DateOnly day) => Holidays.Any(h => h.Date == day);

    private async Task LoadAsync()
    {
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId); }
        catch (TimeZoneNotFoundException) { zone = TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, TimeSpan.FromHours(-5), TimeZoneId, TimeZoneId); }

        Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        MonthStart = new DateOnly(Today.Year, Today.Month, 1);
        Holidays = await setup.HolidaysAsync(MonthStart.Year, MonthStart.Month, Ct);

        // Only a configured holiday of the current month can be selected; the API enforces this again.
        if (Date is { } d && (d < MonthStart || d > MonthStart.AddMonths(1).AddDays(-1) || !IsHoliday(d)))
        {
            Date = null;
        }

        if (Date is { } selected)
        {
            var employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, null), p, s, Ct));
            var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
            Employees = employees.Select(e => new SelectListItem(e.FullName, e.Id.ToString())).ToList();
            Periods = periods.Where(p => p.Status == PayrollPeriodStatus.Open && p.StartDate <= selected && p.EndDate >= selected)
                .Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString())).ToList();
            Premium = Premium with { HolidayDate = selected };
        }
    }
}
