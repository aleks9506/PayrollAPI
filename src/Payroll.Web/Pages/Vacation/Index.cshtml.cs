using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Vacation;

public sealed class IndexModel(IOperationsApi operations, IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? EmployeeId { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;

    [BindProperty] public VacationUsageRequest Usage { get; set; } = new(1m, DateOnly.FromDateTime(DateTime.UtcNow), null);
    [BindProperty] public VacationAdjustmentRequest Adjustment { get; set; } = new(0m, DateOnly.FromDateTime(DateTime.UtcNow), "");
    [BindProperty] public DateOnly AccrueAsOf { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);

    public bool IsStaff => Me.IsInRole(RoleSets.Staff);
    public bool CanWrite => Me.IsInRole(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll);
    public IReadOnlyList<SelectListItem> Employees { get; private set; } = [];
    public VacationBalanceDto? Balance { get; private set; }
    public EmployeeDto? Employee { get; private set; }
    public PagedResult<VacationTransactionDto> Transactions { get; private set; } = new([], 1, 25, 0);

    public async Task OnGetAsync() => await LoadAsync();

    public Task<IActionResult> OnPostUsageAsync() =>
        ActAsync(ModelState.IsValid, () => operations.RecordUsageAsync(EmployeeId!.Value, Usage, Ct), "Vacation usage recorded.", "Usage");

    public Task<IActionResult> OnPostAdjustAsync() =>
        ActAsync(ModelState.IsValid, () => operations.AdjustVacationAsync(EmployeeId!.Value, Adjustment, Ct), "Vacation adjustment recorded.", "Adjustment");

    public Task<IActionResult> OnPostAccrueAsync() =>
        ActAsync(true, () => operations.AccrueVacationAsync(EmployeeId!.Value, new AccrueVacationRequest(AccrueAsOf), Ct), "Vacation accrual recorded.", "AccrueAsOf");

    private async Task<IActionResult> ActAsync(bool valid, Func<Task> action, string success, string prefix)
    {
        if (EmployeeId is null)
        {
            return RedirectToPage();
        }

        if (valid && await TryAsync(action, prefix))
        {
            Success = success;
            return RedirectToPage(new { employeeId = EmployeeId });
        }

        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        if (IsStaff)
        {
            var employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(new EmployeeFilter(null, null, null, null), p, s, Ct));
            Employees = employees.Select(e => new SelectListItem(e.FullName, e.Id.ToString())).ToList();
        }

        if (EmployeeId is { } id)
        {
            Employee = await people.EmployeeAsync(id, Ct);
            Balance = await operations.VacationBalanceAsync(id, DateOnly.FromDateTime(DateTime.UtcNow), Ct);
            Transactions = await operations.VacationTransactionsAsync(id, Math.Max(1, PageNumber), 25, Ct);
        }
    }
}
