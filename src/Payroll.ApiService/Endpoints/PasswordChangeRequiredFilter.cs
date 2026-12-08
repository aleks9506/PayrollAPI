namespace Payroll.ApiService.Endpoints;

internal sealed class PasswordChangeRequiredFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!http.User.HasClaim("must_change_password", "true") || IsAllowedDuringPasswordChange(http.Request))
        {
            return next(context);
        }

        return ValueTask.FromResult<object?>(Results.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Password change required",
            detail: "Change your temporary password before using this API."));
    }

    private static bool IsAllowedDuringPasswordChange(HttpRequest request) =>
        request.Path.Equals("/api/v1/auth/change-password", StringComparison.OrdinalIgnoreCase)
        || request.Path.Equals("/api/v1/auth/me", StringComparison.OrdinalIgnoreCase)
        || request.Path.Equals("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
        || (HttpMethods.IsGet(request.Method)
            && request.Path.Equals("/api/v1/companies", StringComparison.OrdinalIgnoreCase));
}
