using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Companies;

[AllowNoCompany]
public sealed class SelectModel : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public IReadOnlyList<CompanyOption> Companies { get; private set; } = [];

    public IActionResult OnGet()
    {
        Companies = Me.Session?.Companies ?? [];
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid companyId)
    {
        // Only companies the API reported for this user at sign-in can be selected; the API still checks membership per call.
        if (!await Me.SelectCompanyAsync(companyId, Ct))
        {
            return Forbid();
        }

        return !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl) : RedirectToPage("/Index");
    }
}
