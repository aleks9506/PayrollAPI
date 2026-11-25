using Payroll.Domain.Common;

namespace Payroll.Domain.Entities;

/// <summary>
/// Server-side state of a signed-in web user. Not company-scoped: it belongs to a user and is only reachable
/// through the web-session service endpoints. The session id is stored only as a hash and the tokens only encrypted.
/// </summary>
public sealed class WebSession : Entity
{
    public const int DefaultLifetimeMinutes = 1440;

    public required string SessionHash { get; init; }
    public Guid UserId { get; init; }
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public string CompaniesJson { get; set; } = "[]";
    public Guid? SelectedCompanyId { get; set; }

    public required string ProtectedAccessToken { get; set; }
    public required string ProtectedRefreshToken { get; set; }
    public DateTime AccessTokenExpiresAtUtc { get; set; }

    /// <summary>Incremented on every token rotation; used for compare-and-swap so a stale writer cannot overwrite newer tokens.</summary>
    public int TokenVersion { get; set; }

    /// <summary>While in the future, one web instance holds the right to rotate the refresh token.</summary>
    public DateTime? RefreshLeaseUntilUtc { get; set; }

    public DateTime CreatedAtUtc { get; init; }
    public DateTime LastSeenAtUtc { get; set; }

    /// <summary>Sliding lifetime, editable per row. The session expires <c>LifetimeMinutes</c> after it was last seen.</summary>
    public int LifetimeMinutes { get; set; } = DefaultLifetimeMinutes;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}
