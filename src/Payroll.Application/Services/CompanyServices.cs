using System.Security.Cryptography;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface ICompanyService
{
    Task<PagedResult<CompanyDto>> ListAsync(PageRequest page, CancellationToken ct);
    Task<CompanyDto> GetByIdAsync(Guid companyId, CancellationToken ct);
    Task<CompanyDto> CreateAsync(CompanyRequest request, CancellationToken ct);
    Task<CompanyDto> UpdateAsync(Guid companyId, CompanyRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, CancellationToken ct);
}

public sealed class CompanyService(
    ICompanyAccessService access,
    ICompanyRepository companies,
    IMembershipRepository memberships,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICompanyService
{
    public async Task<PagedResult<CompanyDto>> ListAsync(PageRequest page, CancellationToken ct) =>
        (await companies.ListForUserAsync(access.RequireUserId(), page, ct)).Map(c => c.ToDto());

    public async Task<CompanyDto> GetByIdAsync(Guid companyId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        return (await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId)).ToDto();
    }

    public async Task<CompanyDto> CreateAsync(CompanyRequest request, CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var company = new Company
        {
            LegalName = request.LegalName.Trim(),
            TaxId = request.TaxId.Trim(),
            CountryCode = request.CountryCode.ToUpperInvariant(),
            BaseCurrency = request.BaseCurrency.ToUpperInvariant(),
            TimeZone = request.TimeZone,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };

        await companies.AddAsync(company, ct);
        await memberships.AddAsync(
            new CompanyMembership { CompanyId = company.Id, UserId = userId, Role = CompanyRole.Administrator }, ct);
        await audit.RecordAsync(company.Id, "Company.Created", nameof(Company), company.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return company.ToDto();
    }

    public async Task<CompanyDto> UpdateAsync(Guid companyId, CompanyRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);

        company.LegalName = request.LegalName.Trim();
        company.TaxId = request.TaxId.Trim();
        company.CountryCode = request.CountryCode.ToUpperInvariant();
        company.BaseCurrency = request.BaseCurrency.ToUpperInvariant();
        company.TimeZone = request.TimeZone;

        await audit.RecordAsync(companyId, "Company.Updated", nameof(Company), companyId, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return company.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);

        company.Deactivate();
        await audit.RecordAsync(companyId, "Company.Deactivated", nameof(Company), companyId, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}

public interface ICompanyMembershipService
{
    Task<PagedResult<MembershipDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<MembershipDto> AddUserAsync(Guid companyId, AddMembershipRequest request, CancellationToken ct);
    Task<MembershipDto> UpdateRoleAsync(Guid companyId, Guid userId, UpdateMembershipRequest request, CancellationToken ct);
    Task<TemporaryPasswordDto> ResetPasswordAsync(Guid companyId, Guid userId, CancellationToken ct);
    Task RemoveUserAsync(Guid companyId, Guid userId, CancellationToken ct);
}

public sealed class CompanyMembershipService(
    ICompanyAccessService access,
    IMembershipRepository memberships,
    IUserRepository users,
    IPasswordHashService passwordHasher,
    IRefreshTokenStore refreshTokens,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    IWebSessionStore webSessions,
    TimeProvider clock) : ICompanyMembershipService
{
    public async Task<PagedResult<MembershipDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var result = await memberships.ListAsync(companyId, page, ct);
        var usersById = (await users.GetByIdsAsync(result.Items.Select(m => m.UserId).Distinct().ToArray(), ct))
            .ToDictionary(user => user.Id);
        return result.Map(m =>
        {
            if (!usersById.TryGetValue(m.UserId, out var user))
            {
                throw new InvalidOperationException($"User {m.UserId} for company membership {m.Id} was not found.");
            }

            return m.ToDto(user.DisplayName, user.Email);
        });
    }

    public async Task<MembershipDto> AddUserAsync(Guid companyId, AddMembershipRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var user = await users.GetByEmailAsync(request.Email.Trim(), ct) ?? throw new NotFoundException("User");

        if (await memberships.GetAsync(companyId, user.Id, ct) is not null)
        {
            throw new ConflictException("The user already has a membership in this company.");
        }

        var membership = new CompanyMembership { CompanyId = companyId, UserId = user.Id, Role = request.Role };
        await memberships.AddAsync(membership, ct);
        await audit.RecordAsync(companyId, "Membership.Added", nameof(CompanyMembership), membership.Id, new { user.Id, request.Role }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return membership.ToDto(user.DisplayName, user.Email);
    }

    public async Task<MembershipDto> UpdateRoleAsync(Guid companyId, Guid userId, UpdateMembershipRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var membership = await memberships.GetAsync(companyId, userId, ct) ?? throw new NotFoundException("Membership", userId);
        var user = await users.GetByIdAsync(membership.UserId, ct) ?? throw new NotFoundException("User", membership.UserId);

        await EnsureAdministratorRemainsAsync(membership, request.Role, request.IsActive, ct);
        // Web sessions cache the user's companies and roles, so losing access or changing a role must force a fresh sign-in.
        var accessChanged = membership.Role != request.Role || (membership.IsActive && !request.IsActive);
        membership.Role = request.Role;
        membership.IsActive = request.IsActive;

        await audit.RecordAsync(companyId, "Membership.Updated", nameof(CompanyMembership), membership.Id, new { request.Role, request.IsActive }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        if (accessChanged)
        {
            await webSessions.RevokeAllForUserAsync(userId, ct);
        }

        return membership.ToDto(user.DisplayName, user.Email);
    }

    public async Task<TemporaryPasswordDto> ResetPasswordAsync(Guid companyId, Guid userId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        _ = await memberships.GetAsync(companyId, userId, ct) ?? throw new NotFoundException("Membership", userId);
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User", userId);
        var temporaryPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        user.PasswordHash = passwordHasher.Hash(user, temporaryPassword);
        user.MustChangePassword = true;
        await refreshTokens.RevokeAllForUserAsync(userId, clock.GetUtcNow().UtcDateTime, ct);
        await audit.RecordAsync(companyId, "Membership.PasswordReset", nameof(CompanyMembership), userId,
            new { userId, mustChangePassword = true }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await webSessions.RevokeAllForUserAsync(userId, ct);
        return new TemporaryPasswordDto(user.Id, user.Email, temporaryPassword);
    }

    public async Task RemoveUserAsync(Guid companyId, Guid userId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var membership = await memberships.GetAsync(companyId, userId, ct) ?? throw new NotFoundException("Membership", userId);

        await EnsureAdministratorRemainsAsync(membership, membership.Role, false, ct);
        membership.IsActive = false;

        await audit.RecordAsync(companyId, "Membership.Removed", nameof(CompanyMembership), membership.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await webSessions.RevokeAllForUserAsync(userId, ct);
    }

    private async Task EnsureAdministratorRemainsAsync(CompanyMembership membership, CompanyRole newRole, bool stillActive, CancellationToken ct)
    {
        var losesAdminAccess = membership.IsActive && membership.Role == CompanyRole.Administrator
            && (newRole != CompanyRole.Administrator || !stillActive);

        if (losesAdminAccess && await memberships.CountActiveAdministratorsAsync(membership.CompanyId, ct) <= 1)
        {
            throw new ConflictException("A company must keep at least one active administrator.");
        }
    }
}
