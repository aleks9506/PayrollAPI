using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Employees;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? TeamId { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? RepresentativeId { get; set; }
    [BindProperty(SupportsGet = true)] public EmploymentStatus? Status { get; set; }

    public PagedResult<EmployeeDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<SelectListItem> Teams { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Representatives { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> TeamNames { get; private set; } = new Dictionary<Guid, string>();
    public bool CanManage => Me.IsInRole(RoleSets.PeopleManagement);

    public async Task OnGetAsync()
    {
        var teams = await PagedLookup.AllAsync((p, s) => people.TeamsAsync(p, s, Ct));
        var reps = await PagedLookup.AllAsync((p, s) => people.RepresentativesAsync(p, s, Ct));
        Teams = teams.Select(t => new SelectListItem(t.Name, t.Id.ToString(), t.Id == TeamId)).ToList();
        Representatives = reps.Select(r => new SelectListItem(r.Name, r.Id.ToString(), r.Id == RepresentativeId)).ToList();
        TeamNames = teams.ToDictionary(t => t.Id, t => t.Name);
        Result = await people.EmployeesAsync(new EmployeeFilter(Search, TeamId, RepresentativeId, Status), Math.Max(1, PageNumber), 25, Ct);
    }
}
