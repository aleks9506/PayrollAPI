using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.PayStubs;

public sealed class DetailsModel(IOperationsApi operations) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? EmployeeId { get; set; }

    public PayStubDto Stub { get; private set; } = null!;

    public async Task OnGetAsync(Guid id) => Stub = await operations.PayStubAsync(id, Ct);
}
