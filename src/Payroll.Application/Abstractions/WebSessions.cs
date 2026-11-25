namespace Payroll.Application.Abstractions;

public sealed record NewWebSession(
    Guid UserId,
    string Email,
    string DisplayName,
    string CompaniesJson,
    Guid? SelectedCompanyId,
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAtUtc,
    int? LifetimeMinutes);

public sealed record CreatedWebSession(string SessionId, DateTime ExpiresAtUtc);

public sealed record WebSessionSnapshot(
    Guid UserId,
    string Email,
    string DisplayName,
    string CompaniesJson,
    Guid? SelectedCompanyId,
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAtUtc,
    int TokenVersion,
    int LifetimeMinutes,
    DateTime ExpiresAtUtc);

public sealed record WebSessionContextUpdate(string CompaniesJson, Guid? SelectedCompanyId);

public sealed record WebSessionTokenUpdate(int ExpectedVersion, string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc);

/// <summary>Persistent, multi-instance-safe storage for web sessions. Raw session ids and tokens never rest in the database in clear text.</summary>
public interface IWebSessionStore
{
    Task<CreatedWebSession> CreateAsync(NewWebSession session, CancellationToken ct);

    /// <summary>Returns the live session and slides its expiry; null when unknown, expired, revoked or undecryptable.</summary>
    Task<WebSessionSnapshot?> GetAndTouchAsync(string sessionId, CancellationToken ct);

    Task<bool> UpdateContextAsync(string sessionId, WebSessionContextUpdate update, CancellationToken ct);

    /// <summary>Atomically claims the exclusive right to rotate the refresh token for a short period.</summary>
    Task<bool> TryAcquireRefreshLeaseAsync(string sessionId, TimeSpan lease, CancellationToken ct);

    Task ReleaseRefreshLeaseAsync(string sessionId, CancellationToken ct);

    /// <summary>Stores rotated tokens if <see cref="WebSessionTokenUpdate.ExpectedVersion"/> is still current, and releases the lease.</summary>
    Task<bool> UpdateTokensAsync(string sessionId, WebSessionTokenUpdate update, CancellationToken ct);

    Task RevokeAsync(string sessionId, CancellationToken ct);
    Task<int> RevokeAllForUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Deletes expired sessions and revoked sessions older than the retention window.</summary>
    Task<int> PurgeAsync(CancellationToken ct);
}
