using Microsoft.AspNetCore.Mvc.Rendering;

namespace Payroll.Web.Pages.Reports;

public sealed record ReportFilterModel(IReadOnlyList<SelectListItem> Periods, Guid? PeriodId, string? Currency);
