using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;
using Payroll.Infrastructure.Persistence.Repositories;

namespace Payroll.ApiService.Endpoints;

/// <summary>Only the web application (holding the shared service key) may use the web-session endpoints; user JWTs are not accepted.</summary>
internal sealed class WebSessionServiceKeyFilter(IOptions<WebSessionOptions> options) : IEndpointFilter
{
    public const string HeaderName = "X-Web-Session-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var expected = options.Value.ServiceKey;
        if (string.IsNullOrWhiteSpace(expected))
        {
            // Fail closed when the feature is not configured.
            return TypedResults.NotFound();
        }

        var provided = context.HttpContext.Request.Headers[HeaderName].ToString();
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        return CryptographicOperations.FixedTimeEquals(a, b) ? await next(context) : TypedResults.Unauthorized();
    }
}

internal sealed record RefreshLeaseRequest(int LeaseSeconds);

internal static class WebSessionEndpoints
{
    public static void MapWebSessionEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/web-sessions")
            .ExcludeFromDescription()
            .AllowAnonymous()
            .AddEndpointFilter<WebSessionServiceKeyFilter>();

        g.MapPost("/", async (NewWebSession request, IWebSessionStore store, CancellationToken ct) =>
            TypedResults.Ok(await store.CreateAsync(request, ct)));

        g.MapGet("/{sessionId}", async (string sessionId, IWebSessionStore store, CancellationToken ct) =>
            await store.GetAndTouchAsync(sessionId, ct) is { } snapshot ? (IResult)TypedResults.Ok(snapshot) : TypedResults.NotFound());

        g.MapPut("/{sessionId}/context", async (string sessionId, WebSessionContextUpdate update, IWebSessionStore store, CancellationToken ct) =>
            await store.UpdateContextAsync(sessionId, update, ct) ? (IResult)TypedResults.NoContent() : TypedResults.NotFound());

        g.MapPost("/{sessionId}/refresh-lease", async (string sessionId, RefreshLeaseRequest request, IWebSessionStore store, CancellationToken ct) =>
            await store.TryAcquireRefreshLeaseAsync(sessionId, TimeSpan.FromSeconds(Math.Clamp(request.LeaseSeconds, 5, 120)), ct)
                ? (IResult)TypedResults.NoContent()
                : TypedResults.Conflict());

        g.MapDelete("/{sessionId}/refresh-lease", async (string sessionId, IWebSessionStore store, CancellationToken ct) =>
        {
            await store.ReleaseRefreshLeaseAsync(sessionId, ct);
            return TypedResults.NoContent();
        });

        g.MapPut("/{sessionId}/tokens", async (string sessionId, WebSessionTokenUpdate update, IWebSessionStore store, CancellationToken ct) =>
            await store.UpdateTokensAsync(sessionId, update, ct) ? (IResult)TypedResults.NoContent() : TypedResults.Conflict());

        g.MapDelete("/{sessionId}", async (string sessionId, IWebSessionStore store, CancellationToken ct) =>
        {
            await store.RevokeAsync(sessionId, ct);
            return TypedResults.NoContent();
        });

        g.MapDelete("/by-user/{userId:guid}", async (Guid userId, IWebSessionStore store, CancellationToken ct) =>
            TypedResults.Ok(new { revoked = await store.RevokeAllForUserAsync(userId, ct) }));
    }
}
