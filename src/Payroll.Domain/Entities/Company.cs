using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

public sealed class Company : Entity
{
    public required string LegalName { get; set; }
    public required string TaxId { get; set; }
    public string CountryCode { get; set; } = "CO";
    public string BaseCurrency { get; set; } = "COP";
    public string TimeZone { get; set; } = "America/Bogota";
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAtUtc { get; init; }
    public uint RowVersion { get; set; }

    public void Deactivate() => IsActive = false;
}

/// <summary>Application user. Credentials are held as a hash produced by an established password hasher.</summary>
public sealed class UserAccount : Entity
{
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public string? PasswordHash { get; set; }
}

public sealed class CompanyMembership : CompanyEntity
{
    public Guid UserId { get; init; }
    public CompanyRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RefreshToken : Entity
{
    public Guid UserId { get; init; }
    public required string TokenHash { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime ExpiresAtUtc { get; init; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }

    public bool IsActiveAt(DateTime utcNow) => RevokedAtUtc is null && ExpiresAtUtc > utcNow;

    public void Revoke(DateTime utcNow, string? replacedByTokenHash = null)
    {
        RevokedAtUtc ??= utcNow;
        ReplacedByTokenHash ??= replacedByTokenHash;
    }
}
