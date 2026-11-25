using System.Net;
using System.Net.Http.Headers;
using Payroll.Web.Api;

namespace Payroll.Web.Security;

public sealed record NewWebSessionRequest(
    Guid UserId, string Email, string DisplayName, string CompaniesJson, Guid? SelectedCompanyId,
    string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc, int? LifetimeMinutes);

public sealed record CreatedWebSessionResponse(string SessionId, DateTime ExpiresAtUtc);

public sealed record WebSessionSnapshot(
    Guid UserId, string Email, string DisplayName, string CompaniesJson, Guid? SelectedCompanyId,
    string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc, int TokenVersion, int LifetimeMinutes, DateTime ExpiresAtUtc);

public sealed record WebSessionContextRequest(string CompaniesJson, Guid? SelectedCompanyId);

public sealed record WebSessionTokensRequest(int ExpectedVersion, string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc);

/// <summary>Talks to the API's service-key-protected web-session endpoints. The Web project holds no persistence of its own.</summary>
public interface IWebSessionStoreClient
{
    Task<CreatedWebSessionResponse> CreateAsync(NewWebSessionRequest request, CancellationToken ct);
    Task<WebSessionSnapshot?> GetAsync(string sessionId, CancellationToken ct);
    Task UpdateContextAsync(string sessionId, WebSessionContextRequest request, CancellationToken ct);
    Task<bool> TryAcquireRefreshLeaseAsync(string sessionId, int leaseSeconds, CancellationToken ct);
    Task ReleaseRefreshLeaseAsync(string sessionId, CancellationToken ct);
    Task<bool> UpdateTokensAsync(string sessionId, WebSessionTokensRequest request, CancellationToken ct);
    Task RevokeAsync(string sessionId, CancellationToken ct);
}

public sealed class WebSessionStoreClient(HttpClient http) : IWebSessionStoreClient
{
    public const string ClientName = "payroll-web-sessions";
    public const string ServiceKeyHeader = "X-Web-Session-Key";
    private const string Path = PayrollApiClient.BasePath + "web-sessions";

    public async Task<CreatedWebSessionResponse> CreateAsync(NewWebSessionRequest request, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Path, request, PayrollApiClient.JsonOptions, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CreatedWebSessionResponse>(PayrollApiClient.JsonOptions, ct)
            ?? throw new HttpRequestException("The session service returned an empty response.");
    }

    public async Task<WebSessionSnapshot?> GetAsync(string sessionId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{Path}/{Uri.EscapeDataString(sessionId)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<WebSessionSnapshot>(PayrollApiClient.JsonOptions, ct);
    }

    public async Task UpdateContextAsync(string sessionId, WebSessionContextRequest request, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync($"{Path}/{Uri.EscapeDataString(sessionId)}/context", request, PayrollApiClient.JsonOptions, ct);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
        }
    }

    public async Task<bool> TryAcquireRefreshLeaseAsync(string sessionId, int leaseSeconds, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(
            $"{Path}/{Uri.EscapeDataString(sessionId)}/refresh-lease", new { leaseSeconds }, PayrollApiClient.JsonOptions, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task ReleaseRefreshLeaseAsync(string sessionId, CancellationToken ct)
    {
        using var response = await http.DeleteAsync($"{Path}/{Uri.EscapeDataString(sessionId)}/refresh-lease", ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> UpdateTokensAsync(string sessionId, WebSessionTokensRequest request, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync($"{Path}/{Uri.EscapeDataString(sessionId)}/tokens", request, PayrollApiClient.JsonOptions, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task RevokeAsync(string sessionId, CancellationToken ct)
    {
        using var response = await http.DeleteAsync($"{Path}/{Uri.EscapeDataString(sessionId)}", ct);
        response.EnsureSuccessStatusCode();
    }
}
