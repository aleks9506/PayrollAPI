using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Audit;

[CompanyRoles(CompanyRole.Administrator)]
public sealed class IndexModel(IOperationsApi operations) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true)] public string? EntityType { get; set; }

    public PagedResult<AuditEventDto> Result { get; private set; } = new([], 1, 50, 0);

    public async Task OnGetAsync()
    {
        var from = From?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = To?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        Result = await operations.AuditAsync(from, to, string.IsNullOrWhiteSpace(EntityType) ? null : EntityType.Trim(), Math.Max(1, PageNumber), 50, Ct);
    }
}
