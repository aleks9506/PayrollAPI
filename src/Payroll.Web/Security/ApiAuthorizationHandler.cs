using System.Net.Http.Headers;
using Payroll.Web.Api;

namespace Payroll.Web.Security;

/// <summary>Lets the login flow call the API with a freshly issued token before a session exists.</summary>
public static class ApiCallContext
{
    private static readonly AsyncLocal<string?> Override = new();

    public static IDisposable UseToken(string token)
    {
        Override.Value = token;
        return new Scope();
    }

    internal static string? Current => Override.Value;

    private sealed class Scope : IDisposable
    {
        public void Dispose() => Override.Value = null;
    }
}

/// <summary>Attaches the signed-in user's access token (held server-side) to outgoing API calls.</summary>
public sealed class ApiAuthorizationHandler(IHttpContextAccessor accessor, IWebSessionManager sessions) : DelegatingHandler
{
    public const string SessionClaim = "sid";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = ApiCallContext.Current;
        if (token is null)
        {
            var sessionId = accessor.HttpContext?.User.FindFirst(SessionClaim)?.Value;
            if (sessionId is not null)
            {
                token = await sessions.GetAccessTokenAsync(sessionId, cancellationToken);
            }
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
