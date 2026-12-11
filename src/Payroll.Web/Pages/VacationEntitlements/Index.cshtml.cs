using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.VacationEntitlements;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }

    [BindProperty]
    public CreateVacationEntitlementConfigurationRequest Input { get; set; } = new("CO", 15m, "working_days", DateOnly.FromDateTime(DateTime.UtcNow), null);

    public PagedResult<VacationEntitlementConfigurationDto> Result { get; private set; } = new([], 1, 25, 0);
    public VacationEntitlementConfigurationDto? EditModel { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            EditModel = await setup.VacationEntitlementConfigurationAsync(id, Ct);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id)
                {
                    var update = new UpdateVacationEntitlementConfigurationRequest(
                        Input.EntitlementDays,
                        Input.EffectiveTo,
                        true);
                    await setup.UpdateVacationEntitlementConfigurationAsync(id, update, Ct);
                }
                else
                {
                    await setup.CreateVacationEntitlementConfigurationAsync(Input, Ct);
                }
            }))
        {
            Success = "Vacation entitlement configuration saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteVacationEntitlementConfigurationAsync(id, Ct), "Configuration removed.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await setup.VacationEntitlementConfigurationsAsync(Math.Max(1, PageNumber), 25, Ct);
}
