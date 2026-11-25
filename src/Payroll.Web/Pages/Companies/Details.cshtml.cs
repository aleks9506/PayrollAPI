using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Companies;

[AllowNoCompany]
public sealed class DetailsModel(ICompanyApi companies, CompanyDirectory directory) : PayrollPageModel
{
    public CompanyDto Company { get; private set; } = null!;
    public bool CanManage => Me.Session?.Companies.Any(c => c.Id == Company.Id && c.Role == CompanyRole.Administrator) == true;

    [BindProperty] public CompanyRequest Input { get; set; } = new("", "", "", "", "");

    public async Task OnGetAsync(Guid id)
    {
        Company = await companies.GetAsync(id, Ct);
        Input = new CompanyRequest(Company.LegalName, Company.TaxId, Company.CountryCode, Company.BaseCurrency, Company.TimeZone);
    }

    public async Task<IActionResult> OnPostSaveAsync(Guid id)
    {
        if (!ModelState.IsValid || !await TryAsync(async () => await companies.UpdateAsync(id, Input, Ct)))
        {
            Company = await companies.GetAsync(id, Ct);
            return Page();
        }

        await Refresh();
        Success = "Company updated.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        if (!await TryFlashAsync(() => companies.DeactivateAsync(id, Ct), "Company deactivated."))
        {
            return RedirectToPage(new { id });
        }

        await Refresh();
        return RedirectToPage("Index");
    }

    private async Task Refresh()
    {
        if (Me.Session is { } session)
        {
            await directory.RefreshAsync(session, Ct);
        }
    }
}
