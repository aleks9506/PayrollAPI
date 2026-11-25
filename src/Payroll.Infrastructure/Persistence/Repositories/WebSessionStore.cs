using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence.Repositories;

public sealed class WebSessionOptions
{
    public const string SectionName = "WebSessions";

    /// <summary>Shared secret the web application presents to the session endpoints. Required; supply via secrets or environment.</summary>
    public string? ServiceKey { get; set; }

    /// <summary>Lifetime applied to new sessions when the caller does not specify one (stored per row in <c>LifetimeMinutes</c>).</summary>
    public int DefaultLifetimeMinutes { get; set; } = WebSession.DefaultLifetimeMinutes;

    /// <summary>Upper bound for any session lifetime; refresh tokens themselves last 7 days.</summary>
    public int MaxLifetimeMinutes { get; set; } = 10080;

    public int PurgeIntervalMinutes { get; set; } = 60;
    public int RevokedRetentionHours { get; set; } = 24;
}

internal sealed class WebSessionStore(
    PayrollDbContext db,
    IDataProtectionProvider dataProtection,
    IOptions<WebSessionOptions> options,
    TimeProvider clock) : IWebSessionStore
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(60);
    private readonly WebSessionOptions _options = options.Value;
    private readonly IDataProtector _protector = dataProtection.CreateProtector("Payroll.WebSessions.Tokens.v1");

    public async Task<CreatedWebSession> CreateAsync(NewWebSession request, CancellationToken ct)
    {
        var lifetime = request.LifetimeMinutes ?? _options.DefaultLifetimeMinutes;
        if (lifetime < 1 || lifetime > _options.MaxLifetimeMinutes)
        {
            throw new ArgumentOutOfRangeException(nameof(request), $"Session lifetime must be between 1 and {_options.MaxLifetimeMinutes} minutes.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(sessionId);
        var tokens = TokenProtector(hash);

        var session = new WebSession
        {
            SessionHash = hash,
            UserId = request.UserId,
            Email = request.Email,
            DisplayName = request.DisplayName,
            CompaniesJson = request.CompaniesJson,
            SelectedCompanyId = request.SelectedCompanyId,
            ProtectedAccessToken = tokens.Protect(request.AccessToken),
            ProtectedRefreshToken = tokens.Protect(request.RefreshToken),
            AccessTokenExpiresAtUtc = request.AccessTokenExpiresAtUtc,
            CreatedAtUtc = now,
            LastSeenAtUtc = now,
            LifetimeMinutes = lifetime,
            ExpiresAtUtc = now.AddMinutes(lifetime)
        };

        db.WebSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new CreatedWebSession(sessionId, session.ExpiresAtUtc);
    }

    public async Task<WebSessionSnapshot?> GetAndTouchAsync(string sessionId, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        var now = clock.GetUtcNow().UtcDateTime;
        var row = await db.WebSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.SessionHash == hash && s.RevokedAtUtc == null && s.ExpiresAtUtc > now, ct);
        if (row is null)
        {
            return null;
        }

        string accessToken, refreshToken;
        try
        {
            var tokens = TokenProtector(hash);
            accessToken = tokens.Unprotect(row.ProtectedAccessToken);
            refreshToken = tokens.Unprotect(row.ProtectedRefreshToken);
        }
        catch (CryptographicException)
        {
            // Keys were lost or rotated away: the tokens are unrecoverable, so the session is unusable.
            await RevokeAsync(sessionId, ct);
            return null;
        }

        var expires = row.ExpiresAtUtc;
        if (now - row.LastSeenAtUtc > TouchInterval)
        {
            expires = now.AddMinutes(row.LifetimeMinutes);
            await db.WebSessions
                .Where(s => s.Id == row.Id && s.RevokedAtUtc == null)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAtUtc, now).SetProperty(s => s.ExpiresAtUtc, expires), ct);
        }

        return new WebSessionSnapshot(
            row.UserId, row.Email, row.DisplayName, row.CompaniesJson, row.SelectedCompanyId,
            accessToken, refreshToken, row.AccessTokenExpiresAtUtc, row.TokenVersion, row.LifetimeMinutes, expires);
    }

    public async Task<bool> UpdateContextAsync(string sessionId, WebSessionContextUpdate update, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.WebSessions
            .Where(s => s.SessionHash == hash && s.RevokedAtUtc == null && s.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.CompaniesJson, update.CompaniesJson)
                .SetProperty(s => s.SelectedCompanyId, update.SelectedCompanyId), ct);
        return rows == 1;
    }

    public async Task<bool> TryAcquireRefreshLeaseAsync(string sessionId, TimeSpan lease, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        var now = clock.GetUtcNow().UtcDateTime;
        var until = now.Add(lease);
        var rows = await db.WebSessions
            .Where(s => s.SessionHash == hash && s.RevokedAtUtc == null && s.ExpiresAtUtc > now
                && (s.RefreshLeaseUntilUtc == null || s.RefreshLeaseUntilUtc < now))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RefreshLeaseUntilUtc, until), ct);
        return rows == 1;
    }

    public async Task ReleaseRefreshLeaseAsync(string sessionId, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        await db.WebSessions
            .Where(s => s.SessionHash == hash)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RefreshLeaseUntilUtc, (DateTime?)null), ct);
    }

    public async Task<bool> UpdateTokensAsync(string sessionId, WebSessionTokenUpdate update, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        var tokens = TokenProtector(hash);
        var access = tokens.Protect(update.AccessToken);
        var refresh = tokens.Protect(update.RefreshToken);
        var rows = await db.WebSessions
            .Where(s => s.SessionHash == hash && s.RevokedAtUtc == null && s.TokenVersion == update.ExpectedVersion)
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.ProtectedAccessToken, access)
                .SetProperty(s => s.ProtectedRefreshToken, refresh)
                .SetProperty(s => s.AccessTokenExpiresAtUtc, update.AccessTokenExpiresAtUtc)
                .SetProperty(s => s.TokenVersion, s => s.TokenVersion + 1)
                .SetProperty(s => s.RefreshLeaseUntilUtc, (DateTime?)null), ct);
        return rows == 1;
    }

    public async Task RevokeAsync(string sessionId, CancellationToken ct)
    {
        var hash = Hash(sessionId);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.WebSessions
            .Where(s => s.SessionHash == hash && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAtUtc, now), ct);
    }

    public Task<int> RevokeAllForUserAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.WebSessions
            .Where(s => s.UserId == userId && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAtUtc, now), ct);
    }

    public Task<int> PurgeAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var revokedBefore = now.AddHours(-_options.RevokedRetentionHours);
        return db.WebSessions
            .Where(s => s.ExpiresAtUtc < now || (s.RevokedAtUtc != null && s.RevokedAtUtc < revokedBefore))
            .ExecuteDeleteAsync(ct);
    }

    private static string Hash(string sessionId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId)));

    // Binding the ciphertext to the session hash stops a token blob from being replayed under another session row.
    private IDataProtector TokenProtector(string sessionHash) => _protector.CreateProtector(sessionHash);
}

/// <summary>Periodically removes expired and long-revoked web sessions.</summary>
internal sealed class WebSessionPurgeService(
    IServiceScopeFactory scopes,
    IOptions<WebSessionOptions> options,
    ILogger<WebSessionPurgeService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.PurgeIntervalMinutes));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var removed = await scope.ServiceProvider.GetRequiredService<IWebSessionStore>().PurgeAsync(stoppingToken);
                if (removed > 0)
                {
                    logger.LogInformation("Purged {Count} expired web sessions.", removed);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Web session purge failed; it will be retried on the next interval.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
