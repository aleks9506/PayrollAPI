using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.PayItems;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }

    [BindProperty]
    public PayrollItemDefinitionRequest Input { get; set; } = new(
        "", "", PayrollItemCategory.Earning, CalculationMethod.FixedAmount, PayerType.Employee, null,
        DateOnly.FromDateTime(DateTime.UtcNow), null);

    public PagedResult<PayrollItemDefinitionDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var i = await setup.ItemAsync(id, Ct);
            Input = new PayrollItemDefinitionRequest(i.Code, i.Name, i.Category, i.CalculationMethod, i.Payer, i.IsTaxable, i.EffectiveFrom, i.EffectiveTo);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdateItemAsync(id, Input, Ct);
                else await setup.CreateItemAsync(Input, Ct);
            }))
        {
            Success = "Payroll item saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteItemAsync(id, Ct), "Payroll item deactivated.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await setup.ItemsAsync(Math.Max(1, PageNumber), 25, Ct);
}
