using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Authorization;
using Payroll.Web.Api;

namespace Payroll.Web.Security;

/// <summary>Role groups mirroring the API authorization policies. They only decide what the UI shows; the API enforces access.</summary>
public static class RoleSets
{
    public static readonly CompanyRole[] Staff = [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver];
    public static readonly CompanyRole[] PeopleManagement = [CompanyRole.Administrator, CompanyRole.HumanResources];
    public static readonly CompanyRole[] PayrollOperations = [CompanyRole.Administrator, CompanyRole.Payroll];
    public static readonly CompanyRole[] Approvers = [CompanyRole.Administrator, CompanyRole.Approver];
    public static readonly CompanyRole[] Administrators = [CompanyRole.Administrator];
    public static readonly CompanyRole[] Everyone = [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver, CompanyRole.Employee];
}

/// <summary>Restricts a page to the listed roles in the selected company. Without roles, any member may open it.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class CompanyRolesAttribute(params CompanyRole[] roles) : Attribute
{
    public IReadOnlyList<CompanyRole> Roles { get; } = roles;
}

/// <summary>The page works without a selected company (company list/selection, account pages).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AllowNoCompanyAttribute : Attribute;

public interface IUserContext
{
    bool IsAuthenticated { get; }
    WebSession? Session { get; }
    string DisplayName { get; }
    Guid? CompanyId { get; }
    CompanyOption? Company { get; }
    CompanyRole? Role { get; }
    bool IsInRole(params CompanyRole[] roles);
    Guid RequireCompanyId();
    Task<bool> SelectCompanyAsync(Guid companyId, CancellationToken ct);
}

public sealed class UserContext(IHttpContextAccessor accessor, IWebSessionManager sessions) : IUserContext
{
    private WebSession? _session;
    private bool _resolved;

    public WebSession? Session
    {
        get
        {
            if (!_resolved)
            {
                // Loaded once per request by the cookie's OnValidatePrincipal, so this never hits the store.
                _session = sessions.GetLoaded(accessor.HttpContext?.User.FindFirst(ApiAuthorizationHandler.SessionClaim)?.Value);
                _resolved = true;
            }

            return _session;
        }
    }

    public bool IsAuthenticated => Session is not null;
    public string DisplayName => Session?.DisplayName ?? string.Empty;
    public Guid? CompanyId => Session?.SelectedCompanyId;
    public CompanyOption? Company => Session?.Companies.FirstOrDefault(c => c.Id == CompanyId);
    public CompanyRole? Role => Company?.Role;

    public bool IsInRole(params CompanyRole[] roles) => Role is { } r && roles.Contains(r);

    public Guid RequireCompanyId() =>
        CompanyId ?? throw new InvalidOperationException("No company is selected for the current session.");

    public async Task<bool> SelectCompanyAsync(Guid companyId, CancellationToken ct)
    {
        if (Session is null || Session.Companies.All(c => c.Id != companyId))
        {
            return false;
        }

        Session.SelectedCompanyId = companyId;
        await sessions.SaveContextAsync(Session, ct);
        return true;
    }
}

/// <summary>
/// Global page filter: enforces "a company is selected" and the page's role hint, and translates API failures
/// (401 -> sign-in, 403 -> access denied, others -> error page) so PageModels stay free of plumbing.
/// </summary>
public sealed class PayrollPageFilter(IUserContext me, IWebSessionManager sessions, ILogger<PayrollPageFilter> logger) : IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    private IActionResult? Gate(PageHandlerExecutingContext context)
    {
        var http = context.HttpContext;
        if (http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null || !me.IsAuthenticated)
        {
            return null;
        }

        if (http.User.HasClaim("must_change_password", "true")
            && !http.Request.Path.Equals("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase)
            && !http.Request.Path.Equals("/Account/Logout", StringComparison.OrdinalIgnoreCase))
        {
            return new RedirectToPageResult("/Account/ChangePassword");
        }

        var model = context.ActionDescriptor.ModelTypeInfo;
        var allowNoCompany = model?.GetCustomAttributes(typeof(AllowNoCompanyAttribute), true).Length > 0;

        if (me.CompanyId is null)
        {
            return allowNoCompany
                ? null
                : new RedirectToPageResult("/Companies/Select", new { returnUrl = http.Request.Path + http.Request.QueryString });
        }

        var roles = model?.GetCustomAttributes(typeof(CompanyRolesAttribute), true).Cast<CompanyRolesAttribute>().SelectMany(a => a.Roles).ToArray();
        return roles is { Length: > 0 } && !me.IsInRole(roles) ? new RedirectToPageResult("/Account/AccessDenied") : null;
    }

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        if (Gate(context) is { } blocked)
        {
            context.Result = blocked;
            return;
        }

        var executed = await next();
        switch (executed.Exception)
        {
            case ApiException { IsUnauthorized: true }:
                executed.ExceptionHandled = true;
                await sessions.RemoveAsync(me.Session?.Id, CancellationToken.None);
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                executed.Result = new RedirectToPageResult("/Account/Login");
                break;
            case ApiException { IsForbidden: true }:
                executed.ExceptionHandled = true;
                executed.Result = new RedirectToPageResult("/Account/AccessDenied");
                break;
            case ApiException ex:
                executed.ExceptionHandled = true;
                logger.LogWarning("API call failed with status {Status}: {Title}", ex.StatusCode, ex.Title);
                SetError(context, ex.IsNotFound ? "The requested record was not found." : ex.Display);
                executed.Result = new RedirectToPageResult("/Error");
                break;
            case HttpRequestException or TaskCanceledException when !context.HttpContext.RequestAborted.IsCancellationRequested:
                executed.ExceptionHandled = true;
                logger.LogError(executed.Exception, "The payroll API could not be reached.");
                SetError(context, "The payroll service is currently unavailable. Please try again shortly.");
                executed.Result = new RedirectToPageResult("/Error");
                break;
        }
    }

    private static void SetError(PageHandlerExecutingContext context, string message)
    {
        var tempData = context.HttpContext.RequestServices
            .GetRequiredService<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>()
            .GetTempData(context.HttpContext);
        tempData["Error"] = message;
    }
}

/// <summary>Shared behaviour for pages that call the API.</summary>
public abstract class PayrollPageModel : PageModel
{
    protected IUserContext Me => HttpContext.RequestServices.GetRequiredService<IUserContext>();
    protected CancellationToken Ct => HttpContext.RequestAborted;

    [TempData] public string? Success { get; set; }
    [TempData] public string? Failure { get; set; }

    /// <summary>Runs an API command; user-correctable failures (400/409/422) become form errors instead of exceptions.</summary>
    protected async Task<bool> TryAsync(Func<Task> action, string prefix = "Input")
    {
        try
        {
            await action();
            return true;
        }
        catch (ApiException ex) when (ex.IsUserCorrectable)
        {
            ex.AddTo(ModelState, prefix);
            return false;
        }
    }

    /// <summary>Like <see cref="TryAsync"/> for one-click actions with no form: failures are flashed on the page.</summary>
    protected async Task<bool> TryFlashAsync(Func<Task> action, string successMessage)
    {
        try
        {
            await action();
            Success = successMessage;
            return true;
        }
        catch (ApiException ex) when (ex.IsUserCorrectable)
        {
            Failure = ex.Display + (ex.Errors.Count > 0 ? " " + string.Join(" ", ex.Errors.SelectMany(e => e.Value)) : string.Empty);
            return false;
        }
    }
}
