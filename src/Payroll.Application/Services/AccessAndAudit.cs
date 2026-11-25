using System.Text.Json;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public sealed class CompanyAccessService(ICurrentUser currentUser, IMembershipRepository memberships, ICompanyContext companyContext)
    : ICompanyAccessService
{
    public Guid RequireUserId() => currentUser.UserId ?? throw new AuthenticationFailedException("Authentication is required.");

    public async Task<CompanyMembership> RequireAsync(Guid companyId, IReadOnlyCollection<CompanyRole> allowedRoles, CancellationToken ct)
    {
        var userId = RequireUserId();

        // Never trust the route's company id alone: membership (of an active company) and role are verified here.
        var membership = await memberships.GetActiveAsync(companyId, userId, ct)
            ?? throw new ForbiddenException();

        if (!allowedRoles.Contains(membership.Role))
        {
            throw new ForbiddenException("Your role does not allow this operation.");
        }

        companyContext.Set(companyId);
        return membership;
    }
}

public sealed class AuditService(ICurrentUser currentUser, IAuditEventRepository events, TimeProvider clock) : IAuditService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task RecordAsync(Guid companyId, string action, string entityType, Guid entityId, object? metadata, CancellationToken ct) =>
        events.AddAsync(new AuditEvent
        {
            CompanyId = companyId,
            ActorUserId = currentUser.UserId ?? Guid.Empty,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OccurredAtUtc = clock.GetUtcNow().UtcDateTime,
            MetadataJson = metadata is null ? null : JsonSerializer.Serialize(metadata, Json)
        }, ct);
}
