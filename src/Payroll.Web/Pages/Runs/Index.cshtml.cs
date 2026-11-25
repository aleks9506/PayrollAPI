using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Runs;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class IndexModel(IPayrollRunApi runs, IPayrollSetupApi setup) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public PayrollRunStatus? Status { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }
    [BindProperty] public Guid NewPeriodId { get; set; }

    public PagedResult<PayrollRunDto> Result { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<SelectListItem> Periods { get; private set; } = [];
    public IReadOnlyDictionary<Guid, PayrollPeriodDto> PeriodMap { get; private set; } = new Dictionary<Guid, PayrollPeriodDto>();
    public bool CanCreate => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        if (NewPeriodId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(NewPeriodId), "Select a payroll period.");
        }
        else
        {
            PayrollRunDto? created = null;
            if (await TryAsync(async () => created = await runs.CreateAsync(new CreatePayrollRunRequest(NewPeriodId), Ct)))
            {
                Success = "Payroll run created.";
                return RedirectToPage("Details", new { id = created!.Id });
            }
        }

        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        Result = await runs.RunsAsync(Status, PeriodId, Math.Max(1, PageNumber), 25, Ct);
        var periods = await PagedLookup.AllAsync((p, s) => setup.PeriodsAsync(p, s, Ct));
        PeriodMap = periods.ToDictionary(p => p.Id);
        Periods = periods.OrderByDescending(p => p.StartDate)
            .Select(p => new SelectListItem($"{Fmt.Date(p.StartDate)} → {Fmt.Date(p.EndDate)}", p.Id.ToString())).ToList();
    }
}
