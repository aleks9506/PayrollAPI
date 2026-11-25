using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Representatives;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty] public RepresentativeRequest Input { get; set; } = new(null, "", null);

    public PagedResult<RepresentativeDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<SelectListItem> Teams { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> TeamNames { get; private set; } = new Dictionary<Guid, string>();
    public bool CanManage => Me.IsInRole(RoleSets.PeopleManagement);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var r = await people.RepresentativeAsync(id, Ct);
            Input = new RepresentativeRequest(r.TeamId, r.Name, r.Code);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await people.UpdateRepresentativeAsync(id, Input, Ct);
                else await people.CreateRepresentativeAsync(Input, Ct);
            }))
        {
            Success = "Representative saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => people.DeleteRepresentativeAsync(id, Ct), "Representative deactivated.");
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Result = await people.RepresentativesAsync(Math.Max(1, PageNumber), 25, Ct);
        var teams = await PagedLookup.AllAsync((p, s) => people.TeamsAsync(p, s, Ct));
        Teams = teams.Select(t => new SelectListItem(t.Name, t.Id.ToString())).ToList();
        TeamNames = teams.ToDictionary(t => t.Id, t => t.Name);
    }
}
