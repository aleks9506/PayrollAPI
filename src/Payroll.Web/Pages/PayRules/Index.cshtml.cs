using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.PayRules;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty(SupportsGet = true)] public string? RuleType { get; set; }

    [BindProperty]
    public PayrollRuleRequest Input { get; set; } = new("", "{}", "", DateOnly.FromDateTime(DateTime.UtcNow), null, null);

    public PagedResult<PayrollRuleDto> Result { get; private set; } = new([], 1, 25, 0);
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            var r = await setup.RuleAsync(id, Ct);
            Input = new PayrollRuleRequest(r.RuleType, r.ParametersJson, r.CountryCode, r.EffectiveFrom, r.EffectiveTo, r.SourceReference);
        }
        else
        {
            Input = Input with { CountryCode = Me.Company?.CountryCode ?? string.Empty };
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdateRuleAsync(id, Input, Ct);
                else await setup.CreateRuleAsync(Input, Ct);
            }))
        {
            Success = "Rule saved as a draft. Publish it to make it effective.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostPublishAsync(Guid id)
    {
        await TryFlashAsync(async () => await setup.PublishRuleAsync(id, Ct), "Rule published.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteRuleAsync(id, Ct), "Rule removed.");
        return RedirectToPage();
    }

    private async Task LoadAsync() => Result = await setup.RulesAsync(RuleType, Math.Max(1, PageNumber), 25, Ct);
}
