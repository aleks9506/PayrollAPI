using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Account;

[AllowNoCompany]
public sealed class ChangePasswordModel(
    IAuthApi auth,
    IUserContext me,
    IWebSessionManager sessions) : PageModel
{
    [BindProperty] public PasswordInput Input { get; set; } = new();

    public sealed class PasswordInput
    {
        [Required, DataType(DataType.Password), StringLength(256)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), StringLength(256, MinimumLength = 12)]
        public string NewPassword { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), Compare(nameof(NewPassword))]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await auth.ChangePasswordAsync(
                new ChangePasswordRequest(Input.CurrentPassword, Input.NewPassword), ct);
        }
        catch (ApiException ex) when (ex.IsUserCorrectable)
        {
            ex.AddTo(ModelState, nameof(Input));
            return Page();
        }

        await sessions.RemoveAsync(me.Session?.Id, CancellationToken.None);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Account/Login", new { passwordChanged = true });
    }
}
