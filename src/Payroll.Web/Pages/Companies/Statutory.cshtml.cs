using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Companies;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.Payroll)]
public sealed class StatutoryModel(IStatutoryPayrollApi statutory, IPayrollSetupApi setup) : PayrollPageModel
{
    public EnableStatutoryPayrollRequest EnableInput { get; set; } =
        new(DateOnly.FromDateTime(DateTime.UtcNow));

    public ContributionBaseClassificationRequest ClassificationInput { get; set; } =
        new(Guid.Empty, string.Empty, true, DateOnly.FromDateTime(DateTime.UtcNow), null, string.Empty);

    public StatutoryConfigurationDto Configuration { get; private set; } = null!;
    public StatutoryReadinessDto Readiness { get; private set; } = null!;
    public PagedResult<ContributionBaseClassificationDto> Classifications { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<PayrollItemDefinitionDto> EarningItems { get; private set; } = [];
    public IReadOnlyList<SelectListItem> BaseCategories { get; private set; } = [];
    public bool CanOperate => Me.IsInRole(RoleSets.PayrollOperations);
    public bool CanEnable => Me.IsInRole(RoleSets.Administrators);

    public async Task OnGetAsync()
    {
        await LoadAsync();
    }

    public async Task<IActionResult> OnPostEnableAsync(
        [Bind(Prefix = nameof(EnableInput))] EnableStatutoryPayrollRequest input)
    {
        EnableInput = input;
        if (ModelState.IsValid && await TryAsync(
            async () => Configuration = await statutory.EnableAsync(EnableInput, Ct),
            nameof(EnableInput)))
        {
            Success = "Statutory payroll enabled.";
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDisableAsync()
    {
        await TryFlashAsync(async () => Configuration = await statutory.DisableAsync(Ct), "Statutory payroll disabled.");
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAddClassificationAsync(
        [Bind(Prefix = nameof(ClassificationInput))] ContributionBaseClassificationRequest input)
    {
        ClassificationInput = input;
        if (ModelState.IsValid && await TryAsync(
            () => statutory.CreateClassificationAsync(ClassificationInput, Ct),
            nameof(ClassificationInput)))
        {
            Success = "Contribution-base classification saved.";
            return RedirectToPage();
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeactivateClassificationAsync(Guid id)
    {
        await TryFlashAsync(() => statutory.DeactivateClassificationAsync(id, Ct), "Classification deactivated.");
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        var asOf = EnableInput.EffectiveFrom == default
            ? DateOnly.FromDateTime(DateTime.UtcNow)
            : EnableInput.EffectiveFrom;

        Configuration = await statutory.ConfigurationAsync(Ct);
        Readiness = await statutory.ReadinessAsync(asOf, Ct);
        Classifications = await statutory.ClassificationsAsync(null, 1, 100, Ct);

        var items = await PagedLookup.AllAsync((p, s) => setup.ItemsAsync(p, s, Ct));
        EarningItems = items.Where(i => i.Category == PayrollItemCategory.Earning && i.IsActive).ToList();
        BaseCategories = Configuration.CountryCode.ToUpperInvariant() switch
        {
            "CO" =>
            [
                new("CO.HEALTH_BASE", "CO.HEALTH_BASE"),
                new("CO.PENSION_BASE", "CO.PENSION_BASE")
            ],
            "EC" => [new("EC.IESS_BASE", "EC.IESS_BASE")],
            _ => []
        };
    }
}
