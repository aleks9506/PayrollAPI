using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Companies;

[CompanyRoles(CompanyRole.Administrator)]
public sealed class MembersModel(ICompanyApi companies, IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty] public AddMembershipRequest Input { get; set; } = new("", CompanyRole.Employee);
    [TempData] public string? TemporaryPassword { get; set; }
    [TempData] public string? TemporaryPasswordEmail { get; set; }

    public PagedResult<MembershipDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<EmployeeDto> AvailableEmployees { get; private set; } = [];
    public IReadOnlyDictionary<string, string> EmployeeNamesByEmail { get; private set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!ModelState.IsValid || !await TryAsync(async () => await companies.AddMembershipAsync(Me.RequireCompanyId(), Input, Ct)))
        {
            await LoadAsync();
            return Page();
        }

        Success = "Member added.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(Guid userId, CompanyRole role, bool isActive)
    {
        await TryFlashAsync(() => companies.UpdateMembershipAsync(Me.RequireCompanyId(), userId, new UpdateMembershipRequest(role, isActive), Ct), "Membership updated.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveAsync(Guid userId)
    {
        await TryFlashAsync(() => companies.RemoveMembershipAsync(Me.RequireCompanyId(), userId, Ct), "Member removed.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostResetPasswordAsync(Guid userId)
    {
        await TryFlashAsync(async () =>
        {
            var result = await companies.ResetTemporaryPasswordAsync(Me.RequireCompanyId(), userId, Ct);
            TemporaryPassword = result.TemporaryPassword;
            TemporaryPasswordEmail = result.UserEmail;
        }, "Temporary password generated. Share it securely; the user must change it at next login.");
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Result = await companies.MembershipsAsync(Me.RequireCompanyId(), Math.Max(1, PageNumber), 25, Ct);

        var allMemberships = await PagedLookup.AllAsync((page, pageSize) =>
            companies.MembershipsAsync(Me.RequireCompanyId(), page, pageSize, Ct));
        var employees = await PagedLookup.AllAsync((page, pageSize) =>
            people.EmployeesAsync(new EmployeeFilter(null, null, null, null), page, pageSize, Ct));

        EmployeeNamesByEmail = employees
            .Where(e => !string.IsNullOrWhiteSpace(e.Email))
            .GroupBy(e => e.Email!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase);

        var memberEmails = allMemberships
            .Select(m => m.UserEmail.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        AvailableEmployees = employees
            .Where(e => e.EmploymentStatus == EmploymentStatus.Active
                && !string.IsNullOrWhiteSpace(e.Email)
                && !memberEmails.Contains(e.Email.Trim()))
            .OrderBy(e => e.LastName)
            .ThenBy(e => e.FirstName)
            .ToList();
    }
}
