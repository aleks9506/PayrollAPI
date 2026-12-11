using Payroll.Web.Api;

namespace Payroll.Web.Pages.Reports;

public sealed class StatutoryBenefitsModel(IOperationsApi operations, IPayrollSetupApi setup, IPeopleApi people)
    : PayrollGridReportPageModel(operations, setup, people)
{
    protected override string ReportType => "statutory-benefits";
}
