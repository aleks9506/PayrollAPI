using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Periods;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }

    [BindProperty]
    public PayrollPeriodRequest Input { get; set; } = new(Guid.Empty, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow));

    public PagedResult<PayrollPeriodDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<SelectListItem> Schedules { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> ScheduleNames { get; private set; } = new Dictionary<Guid, string>();
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var p = await setup.PeriodAsync(id, Ct);
            Input = new PayrollPeriodRequest(p.PayScheduleId, p.StartDate, p.EndDate, p.PayDate);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdatePeriodAsync(id, Input, Ct);
                else await setup.CreatePeriodAsync(Input, Ct);
            }))
        {
            Success = "Payroll period saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeletePeriodAsync(id, Ct), "Payroll period cancelled.");
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Result = await setup.PeriodsAsync(Math.Max(1, PageNumber), 25, Ct);
        var schedules = await PagedLookup.AllAsync((p, s) => setup.SchedulesAsync(p, s, Ct));
        Schedules = schedules.Select(s => new SelectListItem($"{s.Name} ({s.Frequency})", s.Id.ToString())).ToList();
        ScheduleNames = schedules.ToDictionary(s => s.Id, s => s.Name);
    }
}
