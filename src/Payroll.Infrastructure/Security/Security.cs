using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Payroll.ApiService";
    public string Audience { get; set; } = "Payroll.Clients";
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Base64 or plain secret of at least 32 bytes. Required outside Development; supply via secrets or environment.</summary>
    public string? SigningKey { get; set; }
}

/// <summary>Resolves the signing key once: configured key, or an ephemeral random key in Development only.</summary>
public sealed class JwtKeyProvider
{
    public JwtKeyProvider(IOptions<JwtOptions> options, bool allowEphemeral)
    {
        var configured = options.Value.SigningKey;
        byte[] bytes;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            bytes = System.Text.Encoding.UTF8.GetBytes(configured);
            if (bytes.Length < 32)
            {
                throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
            }
        }
        else if (allowEphemeral)
        {
            bytes = RandomNumberGenerator.GetBytes(64);
        }
        else
        {
            throw new InvalidOperationException("Jwt:SigningKey is not configured.");
        }

        Key = new SymmetricSecurityKey(bytes);
    }

    public SymmetricSecurityKey Key { get; }
}

internal sealed class JwtAccessTokenService(IOptions<JwtOptions> options, JwtKeyProvider keys, TimeProvider clock) : IAccessTokenService
{
    public AccessToken CreateAccessToken(UserAccount user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(options.Value.AccessTokenMinutes);
        var token = new JwtSecurityToken(
            options.Value.Issuer,
            options.Value.Audience,
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Name, user.DisplayName),
                new Claim("must_change_password", user.MustChangePassword ? "true" : "false")
            ],
            now,
            expires,
            new SigningCredentials(keys.Key, SecurityAlgorithms.HmacSha256));

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

internal sealed class PasswordHashService : IPasswordHashService
{
    private readonly PasswordHasher<UserAccount> _hasher = new();

    public string Hash(UserAccount user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(UserAccount user, string hash, string password) =>
        _hasher.VerifyHashedPassword(user, hash, password) != PasswordVerificationResult.Failed;
}
