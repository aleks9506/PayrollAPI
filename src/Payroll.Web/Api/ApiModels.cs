using System.ComponentModel.DataAnnotations;

namespace Payroll.Web.Api;

// Web-side view of the API contract (JSON shapes of /api/v1). Kept separate from the backend projects so the web app
// depends only on HTTP, never on Domain/Application/Infrastructure. Enums are serialized as strings by the API.

public enum CompanyRole { Administrator, HumanResources, Payroll, Approver, Employee }
public enum PayFrequency { Weekly, Biweekly, Monthly }
public enum PayType { Salaried, Hourly, Commission }
public enum EmploymentStatus { Active, Inactive, Terminated }
public enum WorkModality { OnSite, Hybrid, Telework, WorkFromHome }
public enum AllowanceType { Transportation, DigitalConnectivity }
public enum PayrollPeriodStatus { Open, Cancelled }
public enum PayrollRunStatus { Draft, Calculated, Submitted, Approved, Rejected, Closed, Cancelled }
public enum PayrollItemCategory { Earning, Deduction, EmployerContribution, StatutoryBenefit }
public enum CalculationMethod { BaseSalary, FixedAmount, RulePercentage, CountryStatutory }
public enum PayerType { Employee, Employer, Both }
public enum VacationTransactionType { Accrual, Use, Adjustment }
public enum ApprovalDecision { Approved, Rejected }
public enum BenefitCalculationMethod { PercentageOfBase, FixedAmount }
public enum BenefitCalculationBase { BaseSalary, GrossEarnings }

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

// ---- Authentication ----
public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAtUtc, string TokenType = "Bearer");
public sealed record MembershipSummaryDto(Guid CompanyId, CompanyRole Role);
public sealed record CurrentUserDto(
    Guid Id, string Email, string DisplayName, bool MustChangePassword, IReadOnlyList<MembershipSummaryDto> Memberships);

// ---- Company ----
public sealed record CompanyRequest(
    [Required, StringLength(200)] string LegalName,
    [Required, StringLength(50)] string TaxId,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode,
    [Required, StringLength(3, MinimumLength = 3)] string BaseCurrency,
    [Required, StringLength(100)] string TimeZone);

public sealed record CompanyDto(Guid Id, string LegalName, string TaxId, string CountryCode, string BaseCurrency, string TimeZone, bool IsActive, DateTime CreatedAtUtc);

public sealed record AddMembershipRequest([Required, EmailAddress] string Email, CompanyRole Role);
public sealed record UpdateMembershipRequest(CompanyRole Role, bool IsActive = true);
public sealed record MembershipDto(
    Guid Id, Guid CompanyId, Guid UserId, string UserDisplayName, string UserEmail, CompanyRole Role, bool IsActive);
public sealed record TemporaryPasswordDto(Guid UserId, string UserEmail, string TemporaryPassword);
public sealed record ChangePasswordRequest(
    [Required, StringLength(256)] string CurrentPassword,
    [Required, StringLength(256, MinimumLength = 12)] string NewPassword);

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

public sealed record EmployeeDto(
    Guid Id, string EmployeeNumber, string FirstName, string LastName, string? Email,     string JobTitle, Guid? DepartmentId, string? DepartmentName,
    Guid? TeamId, Guid? RepresentativeId, DateOnly HireDate, DateOnly? EndDate, EmploymentStatus EmploymentStatus,
    PayType PayType, decimal BaseSalary, string Currency, WorkModality WorkModality, bool EmployerProvidesTransport)
{
    public string FullName => $"{FirstName} {LastName}";
}

public sealed record AssignPayScheduleRequest(Guid PayScheduleId, DateOnly EffectiveFrom);
public sealed record EmployeePayScheduleDto(Guid Id, Guid EmployeeId, Guid PayScheduleId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record EmployeeFilter(string? Search, Guid? TeamId, Guid? RepresentativeId, EmploymentStatus? Status);

// ---- Payroll configuration ----
public sealed record PayrollPeriodRequest(Guid PayScheduleId, DateOnly StartDate, DateOnly EndDate, DateOnly PayDate);
public sealed record PayrollPeriodDto(Guid Id, Guid PayScheduleId, DateOnly StartDate, DateOnly EndDate, DateOnly PayDate, PayrollPeriodStatus Status);

public sealed record PayrollItemDefinitionRequest(
    [Required, StringLength(50)] string Code,
    [Required, StringLength(200)] string Name,
    PayrollItemCategory Category,
    CalculationMethod CalculationMethod,
    PayerType Payer,
    bool? IsTaxable,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record PayrollItemDefinitionDto(
    Guid Id, string Code, string Name, PayrollItemCategory Category, CalculationMethod CalculationMethod, PayerType Payer,
    bool? IsTaxable, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);

public sealed record PayrollRuleRequest(
    [Required, StringLength(100)] string RuleType,
    [Required] string ParametersJson,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    [StringLength(500)] string? SourceReference);

public sealed record PayrollRuleDto(
    Guid Id, string CountryCode, string RuleType, string ParametersJson, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string? SourceReference, int Version, bool IsDraft, bool IsActive);

public sealed record StatutoryConfigurationDto(
    string CountryCode, bool IsEnabled, DateOnly? EffectiveFrom, Guid? EnabledByUserId, DateTime? EnabledAtUtc,
    Guid? DisabledByUserId, DateTime? DisabledAtUtc);

public sealed record EnableStatutoryPayrollRequest(DateOnly EffectiveFrom);
public sealed record StatutoryReadinessDto(string CountryCode, DateOnly AsOf, bool IsReady, IReadOnlyList<string> Issues);

public sealed record ContributionBaseClassificationRequest(
    Guid ItemDefinitionId, string BaseCategory, bool IsIncluded, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    [Required, StringLength(500)] string SourceReference);

public sealed record ContributionBaseClassificationDto(
    Guid Id, Guid ItemDefinitionId, string CountryCode, string BaseCategory, bool IsIncluded,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string SourceReference, bool IsActive);

public sealed record PayrollAdjustmentRequest(
    Guid EmployeeId, Guid PayrollPeriodId, Guid ItemDefinitionId, decimal Amount, [Required, StringLength(500)] string Reason);

public sealed record PayrollAdjustmentDto(
    Guid Id, Guid EmployeeId, Guid PayrollPeriodId, Guid ItemDefinitionId, decimal Amount, string Reason,
    Guid CreatedBy, DateTime CreatedAtUtc, bool IsCancelled,
    string? Source = null, DateOnly? EventDate = null, decimal? BasisAmount = null, decimal? Divisor = null, decimal? Rate = null, int? RuleVersion = null)
{
    public bool IsManaged => Source is not null;
}

public sealed record CommissionRequest(
    Guid EmployeeId, Guid PayrollPeriodId, DateOnly CommissionDate, decimal Amount, [StringLength(500)] string? Reason);

public sealed record HolidayPremiumRequest(Guid EmployeeId, Guid PayrollPeriodId, DateOnly HolidayDate, [StringLength(500)] string? Reason);

public sealed record PublicHolidayRequest(
    DateOnly Date, [Required, StringLength(200)] string Name, [Required, StringLength(500)] string SourceReference);

public sealed record PublicHolidayDto(Guid Id, string CountryCode, DateOnly Date, string Name, string SourceReference, bool IsActive);

// ---- Payroll runs ----
public sealed record CreatePayrollRunRequest(Guid PayrollPeriodId);

public sealed record PayrollRunDto(
    Guid Id, Guid PayrollPeriodId, int RunNumber, PayrollRunStatus Status, Guid CreatedBy, DateTime CreatedAtUtc,
    DateTime? CalculatedAtUtc, DateTime? ApprovedAtUtc, DateTime? ClosedAtUtc, decimal? UsdExchangeRate, DateOnly? UsdExchangeRateDate);

public sealed record PayrollLineDto(
    Guid Id, Guid EmployeeId, Guid ItemDefinitionId, PayrollItemCategory Category, decimal? Quantity, decimal? Rate,
    decimal? CalculationBasis, decimal Amount, string Currency, string? CalculationDetailsJson);

public sealed record ApprovalCommandRequest([StringLength(1000)] string? Comment);
public sealed record ApprovalDto(Guid Id, Guid PayrollRunId, Guid ApproverUserId, ApprovalDecision Decision, string? Comment, DateTime DecidedAtUtc);

// ---- Vacation, exchange rates, pay stubs, reports, audit ----
public sealed record VacationBalanceDto(Guid EmployeeId, DateOnly AsOfDate, decimal AccruedDays, decimal UsedDays, decimal AvailableDays);
public sealed record VacationTransactionDto(Guid Id, Guid EmployeeId, VacationTransactionType Type, decimal Days, DateOnly Date, Guid? PayrollRunId, string? Reason);
public sealed record VacationUsageRequest([Range(0.0001, 1000)] decimal Days, DateOnly Date, [StringLength(500)] string? Reason);
public sealed record VacationAdjustmentRequest(decimal Days, DateOnly Date, [Required, StringLength(500)] string Reason);
public sealed record AccrueVacationRequest(DateOnly AsOfDate);
public sealed record VacationEntitlementConfigurationDto(
    Guid Id, string CountryCode, decimal EntitlementDays, string Unit, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, DateTime CreatedAtUtc);
public sealed record CreateVacationEntitlementConfigurationRequest(
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode,
    [Range(0.0001, 365)] decimal EntitlementDays,
    [Required, StringLength(50)] string Unit,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);
public sealed record UpdateVacationEntitlementConfigurationRequest(
    [Range(0.0001, 365)] decimal EntitlementDays,
    DateOnly? EffectiveTo,
    bool IsActive);

public sealed record ExchangeRateRequest(
    [Required, StringLength(3, MinimumLength = 3)] string FromCurrency,
    [Required, StringLength(3, MinimumLength = 3)] string ToCurrency,
    [Range(0.00000001, 1e12)] decimal Rate,
    DateOnly RateDate,
    [Required, StringLength(200)] string Source);

public sealed record ExchangeRateDto(Guid Id, string FromCurrency, string ToCurrency, decimal Rate, DateOnly RateDate, string Source);

public sealed record PayStubDto(Guid Id, Guid PayrollRunId, Guid EmployeeId, DateTime GeneratedAtUtc);
public sealed record GeneratePayStubRequest(Guid PayrollRunId, Guid EmployeeId);

public sealed record AppliedRateDto(Guid RunId, string FromCurrency, string ToCurrency, decimal Rate, DateOnly RateDate);

public sealed record CostSummaryDto(
    Guid PeriodId, string Currency, decimal GrossEarnings, decimal EmployeeDeductions, decimal EmployerContributions,
    decimal StatutoryBenefits, decimal NetPay, decimal TotalPayrollCost, IReadOnlyList<AppliedRateDto> AppliedRates);

public sealed record RepresentativeTotalDto(
    Guid? RepresentativeId, string? RepresentativeName, decimal GrossEarnings, decimal EmployeeDeductions,
    decimal EmployerContributions, decimal StatutoryBenefits, decimal NetPay, decimal TotalPayrollCost);

public sealed record RepresentativeReportDto(Guid PeriodId, string Currency, IReadOnlyList<RepresentativeTotalDto> Items, IReadOnlyList<AppliedRateDto> AppliedRates);
public sealed record PayrollReportColumnDto(string Key, string Label, bool IsMonetary);
public sealed record PayrollReportRowDto(IReadOnlyList<string?> Labels, IReadOnlyList<decimal?> Values);
public sealed record PayrollReportTotalDto(string Label, IReadOnlyList<decimal?> Values);
public sealed record PayrollReportDto(
    string ReportType, string Title, string CompanyName, Guid PeriodId, DateOnly PeriodStart, DateOnly PeriodEnd,
    string Currency, decimal? Trm, DateOnly? ConversionDate, IReadOnlyList<PayrollReportColumnDto> Columns,
    IReadOnlyList<PayrollReportRowDto> Rows, IReadOnlyList<PayrollReportTotalDto> Totals);

public sealed record AuditEventDto(Guid Id, Guid ActorUserId, string Action, string EntityType, Guid EntityId, DateTime OccurredAtUtc, string? MetadataJson);

public sealed record BenefitItemRequest(string Code, string Name, Guid PayrollItemDefinitionId);
public sealed record BenefitItemDto(Guid Id, string Code, string Name, Guid PayrollItemDefinitionId, bool IsActive);
public sealed record SetBenefitItemStatusRequest(bool IsActive);
public sealed record BenefitsInitializationDto(int BenefitItemsCreated, int ConfigurationsCreated, int EmployeeAssociationsCreated, int ArlRiskClassesCreated);
public sealed record BenefitConfigurationRequest(Guid BenefitItemId, BenefitCalculationMethod CalculationMethod, BenefitCalculationBase CalculationBase, decimal Rate, decimal FixedAmount, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string SourceReference);
public sealed record BenefitConfigurationDto(Guid Id, Guid BenefitItemId, BenefitCalculationMethod CalculationMethod, BenefitCalculationBase CalculationBase, decimal Rate, decimal FixedAmount, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string SourceReference, bool IsActive);
public sealed record EmployeeBenefitAssociationRequest(Guid EmployeeId, Guid BenefitItemId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record EmployeeBenefitAssociationDto(Guid Id, Guid EmployeeId, Guid BenefitItemId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);
public sealed record ArlRiskClassRequest(string Code, string Name, Guid BenefitItemId, decimal Rate, string SourceReference);
public sealed record ArlRiskClassDto(Guid Id, string Code, string Name, Guid BenefitItemId, decimal Rate, string SourceReference, bool IsActive);
public sealed record EmployeeArlRiskClassRequest(Guid EmployeeId, Guid ArlRiskClassId, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record EmployeeArlRiskClassDto(Guid Id, Guid EmployeeId, Guid ArlRiskClassId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);
