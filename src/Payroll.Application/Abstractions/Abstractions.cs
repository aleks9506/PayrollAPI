using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Abstractions;

public interface ICurrentUser
{
    /// <summary>Authenticated user id, or null when the caller is anonymous.</summary>
    Guid? UserId { get; }
}

/// <summary>Holds the company authorized for the current request; used by persistence as a defense-in-depth filter.</summary>
public interface ICompanyContext
{
    Guid? CompanyId { get; }
    void Set(Guid companyId);
}

public interface ICompanyAccessService
{
    /// <summary>Verifies the caller is an active member of the company with one of the allowed roles and scopes the request to it.</summary>
    Task<CompanyMembership> RequireAsync(Guid companyId, IReadOnlyCollection<CompanyRole> allowedRoles, CancellationToken ct);

    Guid RequireUserId();
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);
}

public interface IAuditService
{
    /// <summary>Queues an audit event; it is persisted with the caller's next <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    Task RecordAsync(Guid companyId, string action, string entityType, Guid entityId, object? metadata, CancellationToken ct);
}

public interface IPasswordHashService
{
    string Hash(UserAccount user, string password);
    bool Verify(UserAccount user, string hash, string password);
}

public sealed record AccessToken(string Value, DateTime ExpiresAtUtc);

public interface IAccessTokenService
{
    AccessToken CreateAccessToken(UserAccount user);
}

public interface IPayStubDocumentStore
{
    Task<string> SaveAsync(Guid companyId, Guid payStubId, byte[] content, CancellationToken ct);

    Task<Stream> OpenReadAsync(Guid companyId, string documentReference, CancellationToken ct);
}
