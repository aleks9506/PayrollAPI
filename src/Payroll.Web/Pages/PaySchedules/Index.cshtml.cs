using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.PaySchedules;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty] public PayScheduleRequest Input { get; set; } = new("", PayFrequency.Monthly, null);

    public PagedResult<PayScheduleDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var s = await setup.ScheduleAsync(id, Ct);
            Input = new PayScheduleRequest(s.Name, s.Frequency, s.PayDayRule);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdateScheduleAsync(id, Input, Ct);
                else await setup.CreateScheduleAsync(Input, Ct);
            }))
        {
            Success = "Pay schedule saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteScheduleAsync(id, Ct), "Pay schedule deactivated.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await setup.SchedulesAsync(Math.Max(1, PageNumber), 25, Ct);
}
