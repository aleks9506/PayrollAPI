using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Approvals;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollRunApi runs, IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty] public string? Comment { get; set; }

    public PagedResult<PayrollRunDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyDictionary<Guid, PayrollPeriodDto> PeriodMap { get; private set; } = new Dictionary<Guid, PayrollPeriodDto>();

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostApproveAsync(Guid id)
    {
        await TryFlashAsync(async () => await runs.CommandAsync(id, "approve", Normalize(), Ct), "Run approved.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRejectAsync(Guid id)
    {
        await TryFlashAsync(async () => await runs.CommandAsync(id, "reject", Normalize(), Ct), "Run rejected.");
        return RedirectToPage();
    }

    private string? Normalize() => string.IsNullOrWhiteSpace(Comment) ? null : Comment.Trim();

    private async Task LoadAsync()
    {
        Result = await runs.RunsAsync(PayrollRunStatus.Submitted, null, Math.Max(1, PageNumber), 25, Ct);
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        PeriodMap = periods.ToDictionary(p => p.Id);
    }
}
