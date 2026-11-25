using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Teams;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty] public TeamRequest Input { get; set; } = new("");

    public PagedResult<TeamDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PeopleManagement);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            Input = new TeamRequest((await people.TeamAsync(id, Ct)).Name);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await people.UpdateTeamAsync(id, Input, Ct);
                else await people.CreateTeamAsync(Input, Ct);
            }))
        {
            Success = "Team saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => people.DeleteTeamAsync(id, Ct), "Team deactivated.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await people.TeamsAsync(Math.Max(1, PageNumber), 25, Ct);
}
