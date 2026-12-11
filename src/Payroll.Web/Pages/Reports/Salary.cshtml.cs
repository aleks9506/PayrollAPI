using Payroll.Web.Api;

namespace Payroll.Web.Pages.Reports;

public sealed class SalaryModel(IOperationsApi operations, IPayrollSetupApi setup, IPeopleApi people)
    : PayrollGridReportPageModel(operations, setup, people)
{
    protected override string ReportType => "salary";
}
