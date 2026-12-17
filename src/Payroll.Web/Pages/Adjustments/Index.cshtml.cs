using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Adjustments;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollSetupApi setup, IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Edit { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? EditCommission { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }
    [BindProperty(SupportsGet = true)] public string Tab { get; set; } = "adjustments";

    [BindProperty]
    public PayrollAdjustmentRequest Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, 0m, "");

    public CommissionRequest Commission { get; private set; } = new(Guid.Empty, Guid.Empty, DateOnly.FromDateTime(DateTime.Today), 0m, null);

    public PagedResult<PayrollAdjustmentDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<SelectListItem> Employees { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Items { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> EmployeeNames { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> ItemNames { get; private set; } = new Dictionary<Guid, string>();
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id)
        {
            Tab = "adjustments";
            var a = await setup.AdjustmentAsync(id, Ct);
            Input = new PayrollAdjustmentRequest(a.EmployeeId, a.PayrollPeriodId, a.ItemDefinitionId, a.Amount, a.Reason);
        }
        else if (EditCommission is { } cid)
        {
            Tab = "commission";
            var a = await setup.AdjustmentAsync(cid, Ct);
            Commission = new CommissionRequest(a.EmployeeId, a.PayrollPeriodId, a.EventDate ?? Commission.CommissionDate, a.Amount, a.Reason);
        }
    }

    public async Task<IActionResult> OnPostSaveCommissionAsync([Bind(Prefix = nameof(Commission))] CommissionRequest commission)
    {
        Tab = "commission";
        Commission = commission;
        ModelState.Clear();
        if (!TryValidateModel(Commission, nameof(Commission)))
        {
            await LoadAsync();
            return Page();
        }

        if (await TryAsync(async () =>
            {
                if (EditCommission is { } id) await setup.UpdateCommissionAsync(id, commission, Ct);
                else await setup.CreateCommissionAsync(commission, Ct);
            }, nameof(Commission)))
        {
            Success = "Commission saved.";
            return RedirectToPage(new { periodId = PeriodId, tab = Tab });
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Tab = "adjustments";
        ModelState.Clear();
        if (TryValidateModel(Input, nameof(Input)) && await TryAsync(async () =>
            {
                if (Edit is { } id) await setup.UpdateAdjustmentAsync(id, Input, Ct);
                else await setup.CreateAdjustmentAsync(Input, Ct);
            }))
        {
            Success = "Adjustment saved.";
            return RedirectToPage(new { periodId = PeriodId, tab = Tab });
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await TryFlashAsync(() => setup.DeleteAdjustmentAsync(id, Ct), "Adjustment cancelled.");
        return RedirectToPage(new { periodId = PeriodId });
    }

    private async Task LoadAsync()
    {
        Result = await setup.AdjustmentsAsync(PeriodId, Math.Max(1, PageNumber), 25, Ct);
        var employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, null), p, s, Ct));
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        var items = await PagedLookup.AllAsync((p, s) => setup.ItemsAsync(p, s, Ct));
        Employees = employees.Select(e => new SelectListItem(e.FullName, e.Id.ToString())).ToList();
        Periods = periods.OrderByDescending(p => p.StartDate).Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString())).ToList();
        Items = items.Select(i => new SelectListItem($"{i.Code} — {i.Name}", i.Id.ToString())).ToList();
        EmployeeNames = employees.ToDictionary(e => e.Id, e => e.FullName);
        ItemNames = items.ToDictionary(i => i.Id, i => i.Code);
    }
}
