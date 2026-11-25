using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.ExchangeRates;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }

    [BindProperty]
    public ExchangeRateRequest Input { get; set; } = new("COP", "USD", 0m, DateOnly.FromDateTime(DateTime.UtcNow), "");

    public PagedResult<ExchangeRateDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var r = await setup.RateAsync(id, Ct);
            Input = new ExchangeRateRequest(r.FromCurrency, r.ToCurrency, r.Rate, r.RateDate, r.Source);
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdateRateAsync(id, Input, Ct);
                else await setup.CreateRateAsync(Input, Ct);
            }))
        {
            Success = "Exchange rate saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteRateAsync(id, Ct), "Exchange rate removed.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await setup.RatesAsync(Math.Max(1, PageNumber), 25, Ct);
}
