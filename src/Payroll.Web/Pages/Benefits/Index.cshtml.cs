using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Benefits;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IBenefitsApi benefits, IPayrollSetupApi setup, IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public string Tab { get; set; } = "items";
    [BindProperty(SupportsGet = true)] public Guid? EditConfigurationId { get; set; }
    [BindProperty] public Guid? ConfigurationId { get; set; }
    [BindProperty] public BenefitItemRequest Input { get; set; } = new("", "", Guid.Empty);
    [BindProperty] public BenefitConfigurationRequest ConfigurationInput { get; set; } = new(Guid.Empty, BenefitCalculationMethod.PercentageOfBase, BenefitCalculationBase.BaseSalary, 0, 0, DateOnly.FromDateTime(DateTime.UtcNow), null, "");
    [BindProperty] public EmployeeArlRiskClassRequest ArlAssignmentInput { get; set; } = new(Guid.Empty, Guid.Empty, DateOnly.FromDateTime(DateTime.UtcNow), null);
    [BindProperty] public Guid? AllowanceConfigurationId { get; set; }
    [BindProperty] public AllowanceConfigurationRequest AllowanceInput { get; set; } = new(AllowanceType.Transportation, 249095m, 0m, "COP", new DateOnly(2026, 1, 1), null, "Decreto 1470 de 2025");
    public PagedResult<BenefitItemDto> Items { get; private set; } = new([], 1, 25, 0);
    public PagedResult<BenefitConfigurationDto> Configurations { get; private set; } = new([], 1, 25, 0);
    public PagedResult<PayrollItemDefinitionDto> PayrollItems { get; private set; } = new([], 1, 200, 0);
    public PagedResult<ArlRiskClassDto> RiskClasses { get; private set; } = new([], 1, 200, 0);
    public PagedResult<EmployeeArlRiskClassDto> RiskAssignments { get; private set; } = new([], 1, 25, 0);
    public PagedResult<AllowanceConfigurationDto> Allowances { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<BenefitItemDto> AllBenefitItems { get; private set; } = [];
    public IReadOnlyList<EmployeeDto> AllEmployees { get; private set; } = [];
    public IReadOnlyList<EmployeeDto> Employees { get; private set; } = [];
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        Items = await benefits.ItemsAsync(PageNumber, 25, Ct);
        AllBenefitItems = (await benefits.ItemsAsync(1, 200, Ct)).Items;
        Configurations = await benefits.ConfigurationsAsync(PageNumber, 25, Ct);
        PayrollItems = await setup.ItemsAsync(1, 200, Ct);
        RiskClasses = await benefits.RiskClassesAsync(1, 200, Ct);
        RiskAssignments = await benefits.EmployeeRiskClassesAsync(1, 25, Ct);
        Allowances = await benefits.AllowancesAsync(1, 200, Ct);
        AllEmployees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, null), p, s, Ct));
        Employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, EmploymentStatus.Active), p, s, Ct));
        if (EditConfigurationId is { } id)
        {
            var configuration = Configurations.Items.FirstOrDefault(x => x.Id == id)
                ?? (await benefits.ConfigurationsAsync(1, 200, Ct)).Items.FirstOrDefault(x => x.Id == id);
            if (configuration is not null)
            {
                ConfigurationId = configuration.Id;
                ConfigurationInput = new(
                    configuration.BenefitItemId,
                    configuration.CalculationMethod,
                    configuration.CalculationBase,
                    configuration.Rate,
                    configuration.FixedAmount,
                    configuration.EffectiveFrom,
                    configuration.EffectiveTo,
                    configuration.SourceReference);
            }

        }
    }

    public async Task<IActionResult> OnPostSaveAllowanceAsync()
    {
        Tab = "allowances";
        ModelState.Clear();
        if (TryValidateModel(AllowanceInput, nameof(AllowanceInput))
            && await TryAsync(async () =>
            {
                if (AllowanceConfigurationId is { } id) await benefits.UpdateAllowanceAsync(id, AllowanceInput, Ct);
                else await benefits.CreateAllowanceAsync(AllowanceInput, Ct);
            }))
        {
            Success = AllowanceConfigurationId is null ? "Allowance configuration created." : "Allowance configuration updated.";
            return RedirectToPage(new { tab = "allowances" });
        }
        await OnGetAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAllowanceAsync(Guid id)
    {
        await TryFlashAsync(async () => await benefits.DeleteAllowanceAsync(id, Ct), "Allowance configuration deactivated.");
        return RedirectToPage(new { tab = "allowances" });
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Tab = "items";
        ModelState.Clear();
        if (TryValidateModel(Input, nameof(Input))
            && await TryAsync(async () => await benefits.CreateItemAsync(Input, Ct)))
        {
            Success = "Benefit item saved.";
            return RedirectToPage();
        }
        await OnGetAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostSaveConfigurationAsync()
    {
        Tab = "configurations";
        ModelState.Clear();
        if (TryValidateModel(ConfigurationInput, nameof(ConfigurationInput))
            && await TryAsync(async () =>
            {
                if (ConfigurationId is { } id)
                {
                    await benefits.UpdateConfigurationAsync(id, ConfigurationInput, Ct);
                }
                else
                {
                    await benefits.CreateConfigurationAsync(ConfigurationInput, Ct);
                }
            }))
        {
            Success = ConfigurationId is null ? "Benefit configuration created." : "Benefit configuration updated.";
            return RedirectToPage(new { tab = "configurations" });
        }
        await OnGetAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostToggleAsync(Guid id, bool isActive)
    {
        await TryFlashAsync(async () => await benefits.SetItemStatusAsync(id, isActive, Ct), isActive ? "Benefit item enabled." : "Benefit item disabled.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAssignRiskAsync()
    {
        Tab = "arl";
        ModelState.Clear();
        if (TryValidateModel(ArlAssignmentInput, nameof(ArlAssignmentInput))
            && await TryAsync(async () => await benefits.AssignEmployeeRiskClassAsync(ArlAssignmentInput, Ct)))
        {
            Success = "ARL risk class assigned.";
            return RedirectToPage();
        }
        await OnGetAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostInitializeDefaultsAsync()
    {
        if (await TryAsync(async () => await benefits.InitializeDefaultsAsync(Ct)))
        {
            Success = "Colombian benefit defaults initialized.";
        }
        return RedirectToPage();
    }
}
