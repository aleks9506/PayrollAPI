using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Runs;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class DetailsModel(
    IPayrollRunApi runs,
    IPayrollSetupApi setup,
    IPeopleApi people,
    IStatutoryPayrollApi statutory) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid Id { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty] public string? Comment { get; set; }

    public PayrollRunDto Run { get; private set; } = null!;
    public PayrollPeriodDto? Period { get; private set; }
    public StatutoryConfigurationDto? StatutoryConfiguration { get; private set; }
    public StatutoryReadinessDto? StatutoryReadiness { get; private set; }
    public PagedResult<PayrollLineDto> Lines { get; private set; } = new([], 1, 100, 0);
    public IReadOnlyList<ApprovalDto> Approvals { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> EmployeeNames { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> ItemNames { get; private set; } = new Dictionary<Guid, string>();

    public bool CanOperate => Me.IsInRole(RoleSets.PayrollOperations);
    public bool CanDecide => Me.IsInRole(RoleSets.Approvers);
    public bool CanReopen => Me.IsInRole(RoleSets.Administrators);

    // UI hints only; the API enforces the state machine and roles.
    public bool CanCalculate => CanOperate && Run.Status is PayrollRunStatus.Draft or PayrollRunStatus.Calculated;
    public bool CanSubmit => CanOperate && Run.Status == PayrollRunStatus.Calculated;
    public bool CanApproveOrReject => CanDecide && Run.Status == PayrollRunStatus.Submitted;
    public bool CanClose => CanOperate && Run.Status == PayrollRunStatus.Approved;
    public bool CanCancel => CanOperate && Run.Status is not (PayrollRunStatus.Closed or PayrollRunStatus.Cancelled);
    public bool CanReopenNow => CanReopen && Run.Status is PayrollRunStatus.Rejected or PayrollRunStatus.Approved;
    public bool HasActions => CanCalculate || CanSubmit || CanApproveOrReject || CanClose || CanCancel || CanReopenNow;
    public bool StatutoryEffectiveForPeriod =>
        StatutoryConfiguration is { IsEnabled: true, EffectiveFrom: { } effectiveFrom }
        && Period is not null
        && effectiveFrom <= Period.EndDate;

    public decimal SignedAmount(PayrollItemCategory category, decimal amount) =>
        category == PayrollItemCategory.Deduction ? -Math.Abs(amount) : amount;

    public IEnumerable<(string Currency, PayrollItemCategory Category, decimal Total)> Totals => Lines.Items
        .GroupBy(l => (l.Currency, l.Category))
        .OrderBy(g => g.Key.Currency).ThenBy(g => g.Key.Category)
        .Select(g => (g.Key.Currency, g.Key.Category, SignedAmount(g.Key.Category, g.Sum(l => l.Amount))));

    public async Task OnGetAsync() => await LoadAsync();

    public Task<IActionResult> OnPostCalculateAsync() => ActAsync("calculate", "Calculation completed.");
    public Task<IActionResult> OnPostSubmitAsync() => ActAsync("submit", "Run submitted for approval.");
    public Task<IActionResult> OnPostApproveAsync() => ActAsync("approve", "Run approved.");
    public Task<IActionResult> OnPostRejectAsync() => ActAsync("reject", "Run rejected.");
    public Task<IActionResult> OnPostCloseAsync() => ActAsync("close", "Run closed.");
    public Task<IActionResult> OnPostCancelAsync() => ActAsync("cancel", "Run cancelled.");
    public Task<IActionResult> OnPostReopenAsync() => ActAsync("reopen", "Run reopened as draft.");

    private async Task<IActionResult> ActAsync(string command, string success)
    {
        await TryFlashAsync(async () => await runs.CommandAsync(Id, command, string.IsNullOrWhiteSpace(Comment) ? null : Comment.Trim(), Ct), success);
        return RedirectToPage(new { id = Id });
    }

    private async Task LoadAsync()
    {
        Run = await runs.RunAsync(Id, Ct);
        Period = await setup.PeriodAsync(Run.PayrollPeriodId, Ct);
        StatutoryConfiguration = await statutory.ConfigurationAsync(Ct);
        if (StatutoryEffectiveForPeriod && CanOperate)
        {
            StatutoryReadiness = await statutory.ReadinessAsync(Period!.EndDate, Ct);
        }

        Lines = await runs.LinesAsync(Id, Math.Max(1, PageNumber), 100, Ct);
        Approvals = await runs.ApprovalsAsync(Id, Ct);

        if (Lines.Items.Count > 0)
        {
            var employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, null), p, s, Ct));
            var items = await PagedLookup.AllAsync((p, s) => setup.ItemsAsync(p, s, Ct));
            EmployeeNames = employees.ToDictionary(e => e.Id, e => e.FullName);
            ItemNames = items.ToDictionary(i => i.Id, i => $"{i.Code} — {i.Name}");
        }
    }
}
