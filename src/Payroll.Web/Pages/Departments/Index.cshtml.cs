using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Departments;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty] public DepartmentRequest Input { get; set; } = new("", null);

    public PagedResult<DepartmentDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PeopleManagement);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var department = await people.DepartmentAsync(id, Ct);
            Input = new DepartmentRequest(department.Name, department.Description);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await people.UpdateDepartmentAsync(id, Input, Ct);
                else await people.CreateDepartmentAsync(Input, Ct);
            }))
        {
            Success = "Department saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => people.DeleteDepartmentAsync(id, Ct), "Department deactivated.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await TryFlashAsync(() => people.ActivateDepartmentAsync(id, Ct), "Department activated.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await people.DepartmentsAsync(Math.Max(1, PageNumber), 25, Ct);
}
