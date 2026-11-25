using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Reports;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class CostsModel(IOperationsApi operations, IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Currency { get; set; }

    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public CostSummaryDto? Report { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadPeriodsAsync();
        if (PeriodId is { } id)
        {
            await TryAsync(async () => Report = await operations.CostsAsync(id, Currency ?? string.Empty, Ct), nameof(PeriodId));
        }
    }

    public async Task<IActionResult> OnGetExportAsync()
    {
        if (PeriodId is not { } id)
        {
            return RedirectToPage();
        }

        var file = await operations.ExportCostsAsync(id, Currency ?? string.Empty, Ct);
        Response.RegisterForDispose(file);
        return File(file.Content, file.ContentType, file.FileName);
    }

    private async Task LoadPeriodsAsync()
    {
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        Periods = periods.OrderByDescending(p => p.StartDate)
            .Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString())).ToList();
    }
}
