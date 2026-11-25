using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages;

public sealed class IndexModel(IPayrollSetupApi setup, IPayrollRunApi runs, IOperationsApi operations) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? PeriodId { get; set; }

    public bool IsStaff => Me.IsInRole(RoleSets.Staff);
    public IReadOnlyList<PayrollPeriodDto> Periods { get; private set; } = [];
    public PayrollPeriodDto? Period { get; private set; }
    public IReadOnlyList<PayrollRunDto> PeriodRuns { get; private set; } = [];
    public CostSummaryDto? Costs { get; private set; }
    public string? CostsNote { get; private set; }

    public async Task OnGetAsync()
    {
        if (!IsStaff)
        {
            return;
        }

        var page = await setup.PeriodsAsync(1, 200, Ct);
        Periods = page.Items.OrderByDescending(p => p.StartDate).ToList();
        Period = Periods.FirstOrDefault(p => p.Id == PeriodId) ?? Periods.FirstOrDefault();
        if (Period is null)
        {
            return;
        }

        PeriodRuns = (await runs.RunsAsync(null, Period.Id, 1, 200, Ct)).Items;

        // Cost reports only cover approved/closed runs; anything else is shown as a note, not an error.
        try
        {
            Costs = await operations.CostsAsync(Period.Id, Me.Company?.Currency ?? string.Empty, Ct);
        }
        catch (ApiException ex) when (ex.IsUserCorrectable || ex.IsNotFound)
        {
            CostsNote = ex.Display;
        }
    }

    public IEnumerable<IGrouping<PayrollRunStatus, PayrollRunDto>> RunsByStatus => PeriodRuns.GroupBy(r => r.Status).OrderBy(g => g.Key);
}
