using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.PayStubs;

public sealed class IndexModel(IOperationsApi operations, IPeopleApi people, IPayrollRunApi runs) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? EmployeeId { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty] public Guid RunId { get; set; }

    public bool IsStaff => Me.IsInRole(RoleSets.Staff);
    public bool CanGenerate => Me.IsInRole(RoleSets.PayrollOperations);
    public IReadOnlyList<SelectListItem> Employees { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Runs { get; private set; } = [];
    public PagedResult<PayStubDto> Result { get; private set; } = new([], 1, 25, 0);

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnGetDownloadAsync(Guid id)
    {
        var file = await operations.DownloadPayStubAsync(id, Ct);
        Response.RegisterForDispose(file);
        return File(file.Content, file.ContentType, file.FileName);
    }

    public async Task<IActionResult> OnPostGenerateAsync()
    {
        if (EmployeeId is null || RunId == Guid.Empty)
        {
            ModelState.AddModelError(string.Empty, "Select an employee and a payroll run.");
        }
        else if (await TryAsync(async () => await operations.GeneratePayStubAsync(new GeneratePayStubRequest(RunId, EmployeeId.Value), Ct)))
        {
            Success = "Pay stub generated.";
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

        if (CanGenerate)
        {
            var all = await PagedLookup.AllAsync((p, s) => runs.RunsAsync(null, null, p, s, Ct));
            Runs = all.Where(r => r.Status is PayrollRunStatus.Approved or PayrollRunStatus.Closed)
                .OrderByDescending(r => r.CreatedAtUtc)
                .Select(r => new SelectListItem($"Run #{r.RunNumber} ({r.Status}) — {Fmt.Short(r.PayrollPeriodId)}", r.Id.ToString())).ToList();
        }

        if (EmployeeId is { } id)
        {
            Result = await operations.PayStubsAsync(id, Math.Max(1, PageNumber), 25, Ct);
        }
    }
}
