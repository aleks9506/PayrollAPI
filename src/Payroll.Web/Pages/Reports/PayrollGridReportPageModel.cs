using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Reports;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public abstract class PayrollGridReportPageModel(IOperationsApi operations, IPayrollSetupApi setup, IPeopleApi people)
    : PayrollPageModel
{
    protected abstract string ReportType { get; }

    [BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Currency { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? EmployeeId { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? TeamId { get; set; }

    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Employees { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Teams { get; private set; } = [];
    public PayrollReportDto? Report { get; private set; }
    public string CompanyDisplayName => Me.Company?.Name ?? "Company";

    public async Task OnGetAsync()
    {
        await LoadFiltersAsync();
        if (PeriodId is { } periodId)
        {
            await TryAsync(async () => Report = await operations.PayrollReportAsync(
                ReportType, periodId, Currency, EmployeeId, TeamId, Ct), nameof(PeriodId));
        }
    }

    public async Task<IActionResult> OnGetExportAsync(string format)
    {
        if (PeriodId is not { } periodId)
        {
            return RedirectToPage();
        }

        var file = await operations.ExportPayrollReportAsync(
            ReportType, periodId, Currency, EmployeeId, TeamId, format, Ct);
        Response.RegisterForDispose(file);
        return File(file.Content, file.ContentType, file.FileName);
    }

    private async Task LoadFiltersAsync()
    {
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        Periods = periods.OrderByDescending(p => p.StartDate)
            .Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString()))
            .ToList();

        var teams = await PagedLookup.AllAsync((p, s) => people.TeamsAsync(p, s, Ct));
        Teams = teams.OrderBy(t => t.Name)
            .Select(t => new SelectListItem(t.Name, t.Id.ToString()))
            .ToList();

        var employees = await PagedLookup.AllAsync((p, s) =>
            people.EmployeesAsync(new EmployeeFilter(null, TeamId, null, null), p, s, Ct));
        Employees = employees.OrderBy(e => e.LastName).ThenBy(e => e.FirstName)
            .Select(e => new SelectListItem($"{e.EmployeeNumber} — {e.FullName}", e.Id.ToString()))
            .ToList();
    }
}
