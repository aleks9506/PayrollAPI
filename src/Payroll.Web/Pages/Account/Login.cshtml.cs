using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Account;

[AllowAnonymous]
public sealed class LoginModel(IAuthApi auth, CompanyDirectory directory, IWebSessionManager sessions, ILogger<LoginModel> logger) : PageModel
{
    [BindProperty] public LoginInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool PasswordChanged { get; set; }

    public sealed class LoginInput
    {
        [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
        [Required, DataType(DataType.Password), StringLength(256)] public string Password { get; set; } = string.Empty;
    }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? LocalRedirect(SafeReturnUrl()) : Page();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var tokens = await auth.LoginAsync(new LoginRequest(Input.Email, Input.Password), ct);

            // The session does not exist yet, so the freshly issued token is supplied explicitly for the two bootstrap calls.
            CurrentUserDto user;
            List<CompanyOption> options;
            using (ApiCallContext.UseToken(tokens.AccessToken))
            {
                (user, options) = await directory.LoadAsync(ct);
            }

            var session = await sessions.CreateAsync(tokens, user, options, ct);

            var identity = new ClaimsIdentity(
                [
                    new Claim(ApiAuthorizationHandler.SessionClaim, session.Id),
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, user.DisplayName),
                    new Claim("must_change_password", user.MustChangePassword ? "true" : "false")
                ],
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

            if (session.SelectedCompanyId is null)
            {
                return RedirectToPage("/Companies/Select", new { returnUrl = ReturnUrl });
            }

            return LocalRedirect(SafeReturnUrl());
        }
        catch (ApiException ex) when (ex.StatusCode is 400 or 401 or 403 or 423 or 429)
        {
            logger.LogInformation("Sign-in rejected by the API with status {Status}.", ex.StatusCode);
            ModelState.AddModelError(string.Empty, ex.StatusCode == 429
                ? "Too many attempts. Please wait and try again."
                : "The email or password is incorrect.");
            return Page();
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "The payroll API could not be reached during sign-in.");
            ModelState.AddModelError(string.Empty, "The payroll service is currently unavailable. Please try again shortly.");
            return Page();
        }
    }

    private string SafeReturnUrl() => !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : Url.Page("/Index")!;
}
