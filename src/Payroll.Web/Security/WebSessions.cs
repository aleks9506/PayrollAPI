using System.Net;
using System.Text.Json;
using Payroll.Web.Api;

namespace Payroll.Web.Security;

public sealed record CompanyOption(Guid Id, string Name, string CountryCode, string Currency, CompanyRole Role);

/// <summary>
/// State of one signed-in user, loaded from the API's web-session store once per request.
/// Tokens exist only in server memory for the duration of the request; the browser holds just a session-id cookie.
/// </summary>
public sealed class WebSession(string id)
{
    public string Id { get; } = id;
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public int TokenVersion { get; set; }
    public Guid UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public IReadOnlyList<CompanyOption> Companies { get; set; } = [];
    public Guid? SelectedCompanyId { get; set; }
}

public interface IWebSessionManager
{
    Task<WebSession> CreateAsync(TokenResponse tokens, CurrentUserDto user, IReadOnlyList<CompanyOption> companies, CancellationToken ct);

    /// <summary>Loads the session (one store call per request, then cached on the request); null if unknown, expired or revoked.</summary>
    Task<WebSession?> GetAsync(string? sessionId, CancellationToken ct);

    /// <summary>Returns the session already loaded for the current request, without touching the store.</summary>
    WebSession? GetLoaded(string? sessionId);

    /// <summary>Persists the selected company and company list.</summary>
    Task SaveContextAsync(WebSession session, CancellationToken ct);

    Task RemoveAsync(string? sessionId, CancellationToken ct);

    /// <summary>Returns a valid access token, rotating it (once across all web instances) when about to expire; null if the session is gone.</summary>
    Task<string?> GetAccessTokenAsync(string sessionId, CancellationToken ct);
}

public sealed class WebSessionManager(
    IWebSessionStoreClient store,
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor accessor,
    IConfiguration configuration,
    ILogger<WebSessionManager> logger) : IWebSessionManager
{
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LeaseWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private const int LeaseSeconds = 30;

    public async Task<WebSession> CreateAsync(TokenResponse tokens, CurrentUserDto user, IReadOnlyList<CompanyOption> companies, CancellationToken ct)
    {
        var request = new NewWebSessionRequest(
            user.Id, user.Email, user.DisplayName,
            JsonSerializer.Serialize(companies, PayrollApiClient.JsonOptions),
            companies.Count == 1 ? companies[0].Id : null,
            tokens.AccessToken, tokens.RefreshToken, tokens.AccessTokenExpiresAtUtc,
            configuration.GetValue<int?>("Session:LifetimeMinutes"));

        var created = await store.CreateAsync(request, ct);
        var session = new WebSession(created.SessionId)
        {
            AccessToken = tokens.AccessToken,
            RefreshToken = tokens.RefreshToken,
            AccessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc,
            UserId = user.Id,
            Email = user.Email,
            DisplayName = user.DisplayName,
            Companies = companies,
            SelectedCompanyId = request.SelectedCompanyId
        };
        Cache(session);
        return session;
    }

    public async Task<WebSession?> GetAsync(string? sessionId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(sessionId))
        {
            return null;
        }

        if (GetLoaded(sessionId) is { } cached)
        {
            return cached;
        }

        return await LoadAsync(sessionId, ct);
    }

    public WebSession? GetLoaded(string? sessionId) =>
        sessionId is not null && accessor.HttpContext?.Items.TryGetValue(CacheKey(sessionId), out var value) == true ? value as WebSession : null;

    public async Task SaveContextAsync(WebSession session, CancellationToken ct) =>
        await store.UpdateContextAsync(
            session.Id,
            new WebSessionContextRequest(JsonSerializer.Serialize(session.Companies, PayrollApiClient.JsonOptions), session.SelectedCompanyId),
            ct);

    public async Task RemoveAsync(string? sessionId, CancellationToken ct)
    {
        if (sessionId is null)
        {
            return;
        }

        accessor.HttpContext?.Items.Remove(CacheKey(sessionId));
        await store.RevokeAsync(sessionId, ct);
    }

    public async Task<string?> GetAccessTokenAsync(string sessionId, CancellationToken ct)
    {
        var session = await GetAsync(sessionId, ct);
        if (session is null)
        {
            return null;
        }

        if (IsFresh(session))
        {
            return session.AccessToken;
        }

        var deadline = DateTime.UtcNow + LeaseWait;
        while (true)
        {
            if (await store.TryAcquireRefreshLeaseAsync(sessionId, LeaseSeconds, ct))
            {
                return await RefreshUnderLeaseAsync(sessionId, ct);
            }

            // Another request or instance is rotating the refresh token; wait for its result rather than reusing the old token.
            if (DateTime.UtcNow >= deadline)
            {
                throw new HttpRequestException("The session is being refreshed by another request. Please try again.");
            }

            await Task.Delay(PollInterval, ct);
            var latest = await LoadAsync(sessionId, ct);
            if (latest is null)
            {
                return null;
            }

            if (IsFresh(latest))
            {
                return latest.AccessToken;
            }
        }
    }

    private async Task<string?> RefreshUnderLeaseAsync(string sessionId, CancellationToken ct)
    {
        var leaseReleasedByStore = false;
        try
        {
            // Re-read under the lease: another instance may have rotated the tokens just before we acquired it.
            var current = await LoadAsync(sessionId, ct);
            if (current is null)
            {
                return null;
            }

            if (IsFresh(current))
            {
                return current.AccessToken;
            }

            // Refresh tokens rotate and reuse revokes the whole family, so this call is never retried.
            var client = httpClientFactory.CreateClient(PayrollApiClient.AnonymousClientName);
            using var response = await client.PostAsJsonAsync(
                PayrollApiClient.BasePath + "auth/refresh", new { refreshToken = current.RefreshToken }, PayrollApiClient.JsonOptions, ct);

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Locked)
            {
                await RemoveAsync(sessionId, CancellationToken.None);
                return null;
            }

            response.EnsureSuccessStatusCode();
            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(PayrollApiClient.JsonOptions, ct);
            if (tokens is null)
            {
                await RemoveAsync(sessionId, CancellationToken.None);
                return null;
            }

            // The old refresh token is already spent, so the new pair must be saved even if the request was aborted.
            var saved = await store.UpdateTokensAsync(
                sessionId, new WebSessionTokensRequest(current.TokenVersion, tokens.AccessToken, tokens.RefreshToken, tokens.AccessTokenExpiresAtUtc), CancellationToken.None);
            leaseReleasedByStore = saved;

            if (!saved)
            {
                logger.LogWarning("Token rotation lost a version race; reloading the session.");
                var latest = await LoadAsync(sessionId, ct);
                return latest is not null && IsFresh(latest) ? latest.AccessToken : null;
            }

            current.AccessToken = tokens.AccessToken;
            current.RefreshToken = tokens.RefreshToken;
            current.AccessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc;
            current.TokenVersion++;
            return current.AccessToken;
        }
        finally
        {
            if (!leaseReleasedByStore)
            {
                try
                {
                    await store.ReleaseRefreshLeaseAsync(sessionId, CancellationToken.None);
                }
                catch (HttpRequestException ex)
                {
                    logger.LogWarning(ex, "Could not release the refresh lease; it will expire on its own.");
                }
            }
        }
    }

    private async Task<WebSession?> LoadAsync(string sessionId, CancellationToken ct)
    {
        var snapshot = await store.GetAsync(sessionId, ct);
        if (snapshot is null)
        {
            accessor.HttpContext?.Items.Remove(CacheKey(sessionId));
            return null;
        }

        var session = new WebSession(sessionId)
        {
            AccessToken = snapshot.AccessToken,
            RefreshToken = snapshot.RefreshToken,
            AccessTokenExpiresAtUtc = snapshot.AccessTokenExpiresAtUtc,
            TokenVersion = snapshot.TokenVersion,
            UserId = snapshot.UserId,
            Email = snapshot.Email,
            DisplayName = snapshot.DisplayName,
            Companies = JsonSerializer.Deserialize<List<CompanyOption>>(snapshot.CompaniesJson, PayrollApiClient.JsonOptions) ?? [],
            SelectedCompanyId = snapshot.SelectedCompanyId
        };
        Cache(session);
        return session;
    }

    private static bool IsFresh(WebSession session) => session.AccessTokenExpiresAtUtc - DateTime.UtcNow > RefreshSkew;

    private static string CacheKey(string sessionId) => "payroll.websession:" + sessionId;

    private void Cache(WebSession session)
    {
        if (accessor.HttpContext is { } http)
        {
            http.Items[CacheKey(session.Id)] = session;
        }
    }
}
