using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Account;

[AllowAnonymous]
public sealed class LogoutModel(IAuthApi auth, IUserContext me, IWebSessionManager sessions, ILogger<LogoutModel> logger) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var session = me.Session;
        if (session is not null)
        {
            try
            {
                await auth.LogoutAsync(session.RefreshToken, ct);
            }
            catch (Exception ex) when (ex is ApiException or HttpRequestException)
            {
                // Local sign-out must succeed even if the API cannot revoke the token right now.
                logger.LogWarning("Refresh token revocation failed during sign-out.");
            }

            await sessions.RemoveAsync(session.Id, CancellationToken.None);
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Account/Login");
    }
}
