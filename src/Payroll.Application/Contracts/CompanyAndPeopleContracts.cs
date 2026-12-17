using System.ComponentModel.DataAnnotations;
using Payroll.Domain.Enums;

namespace Payroll.Application.Contracts;

// ---- Authentication ----
public sealed record LoginRequest([Required, EmailAddress, StringLength(256)] string Email, [Required, StringLength(256)] string Password);

public sealed record ChangePasswordRequest(
    [Required, StringLength(256)] string CurrentPassword,
    [Required, StringLength(256, MinimumLength = 12)] string NewPassword);

public sealed record RefreshRequest([Required] string RefreshToken);

public sealed record LogoutRequest([Required] string RefreshToken);

public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc, string TokenType = "Bearer");

public sealed record MembershipSummaryDto(Guid CompanyId, CompanyRole Role);

public sealed record CurrentUserDto(
    Guid Id, string Email, string DisplayName, bool MustChangePassword, IReadOnlyList<MembershipSummaryDto> Memberships);

// ---- Company & access ----
public sealed record CompanyRequest(
    [Required, StringLength(200)] string LegalName,
    [Required, StringLength(50)] string TaxId,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode,
    [Required, StringLength(3, MinimumLength = 3)] string BaseCurrency,
    [Required, StringLength(100)] string TimeZone);

public sealed record CompanyDto(
    Guid Id, string LegalName, string TaxId, string CountryCode, string BaseCurrency, string TimeZone, bool IsActive, DateTime CreatedAtUtc);

public sealed record AddMembershipRequest([Required, EmailAddress] string Email, CompanyRole Role);

public sealed record UpdateMembershipRequest(CompanyRole Role, bool IsActive = true);

public sealed record MembershipDto(
    Guid Id, Guid CompanyId, Guid UserId, string UserDisplayName, string UserEmail, CompanyRole Role, bool IsActive);

public sealed record TemporaryPasswordDto(Guid UserId, string UserEmail, string TemporaryPassword);

// ---- People ----
public sealed record TeamRequest([Required, StringLength(200)] string Name);

public sealed record TeamDto(Guid Id, string Name, bool IsActive);

public sealed record RepresentativeRequest(Guid? TeamId, [Required, StringLength(200)] string Name, [StringLength(50)] string? Code);

public sealed record RepresentativeDto(Guid Id, Guid? TeamId, string Name, string? Code, bool IsActive);

public sealed record DepartmentRequest(
    [Required, StringLength(200)] string Name,
    [StringLength(500)] string? Description);

public sealed record DepartmentDto(Guid Id, string Name, string? Description, bool IsActive);

public sealed record PayScheduleRequest([Required, StringLength(200)] string Name, PayFrequency Frequency, [StringLength(200)] string? PayDayRule);

public sealed record PayScheduleDto(Guid Id, string Name, PayFrequency Frequency, string? PayDayRule, bool IsActive);

public sealed record EmployeeRequest(
    [Required, StringLength(50)] string EmployeeNumber,
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [EmailAddress, StringLength(256)] string? Email,
    [Required, StringLength(150)] string JobTitle,
    Guid? DepartmentId,
    Guid? TeamId,
    Guid? RepresentativeId,
    Guid? UserId,
    DateOnly HireDate,
    DateOnly? EndDate,
    PayType PayType,
    [Range(0, 1e15)] decimal BaseSalary,
    [Required, StringLength(3, MinimumLength = 3)] string Currency,
    [StringLength(200)] string? PaymentDetailsReference,
    WorkModality WorkModality = WorkModality.OnSite,
    bool EmployerProvidesTransport = false);

/// <summary>General employee view; payment details are intentionally excluded.</summary>
public sealed record EmployeeDto(
    Guid Id,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string? Email,
    string JobTitle,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? TeamId,
    Guid? RepresentativeId,
    DateOnly HireDate,
    DateOnly? EndDate,
    EmploymentStatus EmploymentStatus,
    PayType PayType,
    decimal BaseSalary,
    string Currency,
    WorkModality WorkModality,
    bool EmployerProvidesTransport);

public sealed record AssignPayScheduleRequest(Guid PayScheduleId, DateOnly EffectiveFrom);

public sealed record EmployeePayScheduleDto(Guid Id, Guid EmployeeId, Guid PayScheduleId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
