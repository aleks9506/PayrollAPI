using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Employees;

public sealed class DetailsModel(IPeopleApi people, IPayrollSetupApi setup, IBenefitsApi benefits) : PayrollPageModel
{
    public EmployeeDto Employee { get; private set; } = null!;
    public bool CanManage => Me.IsInRole(RoleSets.PeopleManagement);
    public bool IsStaff => Me.IsInRole(RoleSets.Staff);
    public IReadOnlyList<SelectListItem> Schedules { get; private set; } = [];
    public EmployeePayScheduleDto? CurrentPaySchedule { get; private set; }
    public EmployeeAllowanceEligibilityDto? AllowanceEligibility { get; private set; }

    [BindProperty] public DateOnly EffectiveFrom { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    [BindProperty] public Guid PayScheduleId { get; set; }

    public async Task OnGetAsync(Guid id) => await LoadAsync(id);

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await TryFlashAsync(() => people.DeactivateEmployeeAsync(id, Ct), "Employee deactivated. Historical payroll is preserved.");
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAssignAsync(Guid id)
    {
        await TryFlashAsync(
            async () => await people.AssignPayScheduleAsync(id, new AssignPayScheduleRequest(PayScheduleId, EffectiveFrom), Ct),
            "Pay schedule assigned.");
        return RedirectToPage(new { id });
    }

    private async Task LoadAsync(Guid id)
    {
        Employee = await people.EmployeeAsync(id, Ct);
        AllowanceEligibility = await benefits.AllowanceEligibilityAsync(id, DateOnly.FromDateTime(DateTime.UtcNow), Ct);
        if (CanManage)
        {
            CurrentPaySchedule = await people.CurrentPayScheduleAsync(id, Ct);
            var schedules = await PagedLookup.AllAsync((p, s) => setup.SchedulesAsync(p, s, Ct));
            Schedules = schedules.Select(s => new SelectListItem($"{s.Name} ({s.Frequency})", s.Id.ToString())).ToList();
            if (CurrentPaySchedule is not null)
            {
                PayScheduleId = CurrentPaySchedule.PayScheduleId;
                EffectiveFrom = CurrentPaySchedule.EffectiveFrom;
            }
        }
    }
}
