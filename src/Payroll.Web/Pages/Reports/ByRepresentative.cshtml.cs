using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Reports;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class ByRepresentativeModel(IOperationsApi operations, IPayrollSetupApi setup) : PayrollPageModel
{
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public string? Currency { get; set; }

    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public RepresentativeReportDto? Report { get; private set; }

    public async Task OnGetAsync()
    {
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        Periods = periods.OrderByDescending(p => p.StartDate)
            .Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString())).ToList();

        if (PeriodId is { } id)
        {
            await TryAsync(async () => Report = await operations.ByRepresentativeAsync(id, Currency ?? string.Empty, Ct), nameof(PeriodId));
        }
    }
}
