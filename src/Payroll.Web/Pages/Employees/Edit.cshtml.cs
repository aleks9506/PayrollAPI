using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Employees;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources)]
public sealed class EditModel(IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? Id { get; set; }

    [BindProperty]
    public EmployeeRequest Input { get; set; } = new(
        "", "", "", null, "", null, null, null, null, DateOnly.FromDateTime(DateTime.UtcNow), null, PayType.Salaried, 0m,
        "", null, WorkModality.OnSite, false);

    public IReadOnlyList<SelectListItem> Teams { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Representatives { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Departments { get; private set; } = [];
    public bool IsNew => Id is null;

    public async Task OnGetAsync()
    {
        if (Id is { } id)
        {
            var e = await people.EmployeeAsync(id, Ct);
            await LoadListsAsync(e.DepartmentId);

            // The API does not return UserId or PaymentDetailsReference, and an update replaces them, so they start blank.
            Input = new EmployeeRequest(
                e.EmployeeNumber, e.FirstName, e.LastName, e.Email, e.JobTitle, e.DepartmentId, e.TeamId, e.RepresentativeId,
                null, e.HireDate, e.EndDate, e.PayType, e.BaseSalary, e.Currency, null, e.WorkModality, e.EmployerProvidesTransport);
        }
        else
        {
            await LoadListsAsync(null);
            Input = Input with { Currency = Me.Company?.Currency ?? string.Empty };
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (ModelState.IsValid)
        {
            Guid? savedId = Id;
            if (await TryAsync(async () => savedId = Id is { } id
                    ? (await people.UpdateEmployeeAsync(id, Input, Ct)).Id
                    : (await people.CreateEmployeeAsync(Input, Ct)).Id))
            {
                Success = IsNew ? "Employee created." : "Employee updated.";
                return RedirectToPage("Details", new { id = savedId });
            }
        }

        await LoadListsAsync(Input.DepartmentId);
        return Page();
    }

    private async Task LoadListsAsync(Guid? selectedDepartmentId)
    {
        var teams = await PagedLookup.AllAsync((p, s) => people.TeamsAsync(p, s, Ct));
        var reps = await PagedLookup.AllAsync((p, s) => people.RepresentativesAsync(p, s, Ct));
        var departments = await PagedLookup.AllAsync((p, s) => people.DepartmentsAsync(p, s, Ct));
        Teams = teams.Select(t => new SelectListItem(t.Name, t.Id.ToString())).ToList();
        Representatives = reps.Select(r => new SelectListItem(r.Name, r.Id.ToString())).ToList();
        Departments = departments.Where(d => d.IsActive || d.Id == selectedDepartmentId)
            .Select(d => new SelectListItem(d.IsActive ? d.Name : $"{d.Name} (inactive)", d.Id.ToString()))
            .ToList();
    }
}
