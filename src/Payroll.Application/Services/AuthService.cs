using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Domain.Entities;

namespace Payroll.Application.Services;

public sealed class AuthSettings
{
    public int RefreshTokenDays { get; set; } = 7;
}

public interface IAuthService
{
    Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken ct);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct);
    Task RevokeRefreshTokenAsync(LogoutRequest request, CancellationToken ct);
    Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken ct);
}

public sealed class AuthService(
    IUserRepository users,
    IMembershipRepository memberships,
    IPasswordHashService passwordHasher,
    IAccessTokenService accessTokens,
    IRefreshTokenStore refreshTokens,
    IWebSessionStore webSessions,
    ICompanyAccessService access,
    IUnitOfWork unitOfWork,
    IOptions<AuthSettings> settings,
    TimeProvider clock) : IAuthService
{
    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(request.Email.Trim(), ct);
        if (user is null || !user.IsActive || user.PasswordHash is null
            || !passwordHasher.Verify(user, user.PasswordHash, request.Password))
        {
            throw new AuthenticationFailedException();
        }

        return await IssueAsync(user, null, ct);
    }

    public async Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await refreshTokens.GetByHashAsync(Hash(request.RefreshToken), ct)
            ?? throw new AuthenticationFailedException();

        if (stored.RevokedAtUtc is not null)
        {
            // A rotated token was presented again: treat as theft and revoke the whole family.
            await refreshTokens.RevokeAllForUserAsync(stored.UserId, now, ct);
            await unitOfWork.SaveChangesAsync(ct);
            throw new AuthenticationFailedException();
        }

        var user = await users.GetByIdAsync(stored.UserId, ct);
        if (!stored.IsActiveAt(now) || user is null || !user.IsActive)
        {
            throw new AuthenticationFailedException();
        }

        return await IssueAsync(user, stored, ct);
    }

    public async Task RevokeRefreshTokenAsync(LogoutRequest request, CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var stored = await refreshTokens.GetByHashAsync(Hash(request.RefreshToken), ct);
        if (stored is null || stored.UserId != userId)
        {
            return;
        }

        stored.Revoke(clock.GetUtcNow().UtcDateTime);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthenticationFailedException();
        if (user.PasswordHash is null || !passwordHasher.Verify(user, user.PasswordHash, request.CurrentPassword))
        {
            throw new RequestValidationException(nameof(request.CurrentPassword), "The current password is incorrect.");
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            throw new RequestValidationException(nameof(request.NewPassword), "Choose a password different from the temporary password.");
        }

        user.PasswordHash = passwordHasher.Hash(user, request.NewPassword);
        user.MustChangePassword = false;
        await refreshTokens.RevokeAllForUserAsync(userId, clock.GetUtcNow().UtcDateTime, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await webSessions.RevokeAllForUserAsync(userId, ct);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthenticationFailedException();
        var list = await memberships.ListForUserAsync(userId, ct);
        return new CurrentUserDto(
            user.Id, user.Email, user.DisplayName, user.MustChangePassword,
            [.. list.Select(m => new MembershipSummaryDto(m.CompanyId, m.Role))]);
    }

    private async Task<TokenResponse> IssueAsync(UserAccount user, RefreshToken? rotating, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var accessToken = accessTokens.CreateAccessToken(user);

        // Only the hash of a refresh token is persisted.
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var hash = Hash(raw);

        rotating?.Revoke(now, hash);
        await refreshTokens.SaveAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = hash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(settings.Value.RefreshTokenDays)
        }, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new TokenResponse(accessToken.Value, raw, accessToken.ExpiresAtUtc);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
