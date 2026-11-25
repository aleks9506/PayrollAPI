using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Companies;

[AllowNoCompany]
public sealed class IndexModel(ICompanyApi companies, CompanyDirectory directory) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty] public CompanyRequest Input { get; set; } = new("", "", "CO", "COP", "America/Bogota");

    public PagedResult<CompanyDto> Result { get; private set; } = new([], 1, 25, 0);

    public async Task OnGetAsync() => Result = await companies.ListAsync(Math.Max(1, PageNumber), 25, Ct);

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid || !await TryAsync(async () =>
            {
                await companies.CreateAsync(Input, Ct);
                if (Me.Session is { } session)
                {
                    await directory.RefreshAsync(session, Ct);
                }
            }))
        {
            Result = await companies.ListAsync(1, 25, Ct);
            return Page();
        }

        Success = "Company created.";
        return RedirectToPage();
    }
}
