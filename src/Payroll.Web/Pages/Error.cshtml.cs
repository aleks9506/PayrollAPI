using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Payroll.Web.Pages;

[AllowAnonymous]
[IgnoreAntiforgeryToken]
public sealed class ErrorModel : PageModel
{
    [TempData] public string? Error { get; set; }
    public string? RequestId => HttpContext.TraceIdentifier;

    public void OnGet()
    {
    }
}
