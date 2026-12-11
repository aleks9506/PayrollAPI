using System.ComponentModel.DataAnnotations;
using Payroll.Domain.Enums;

namespace Payroll.Application.Contracts;

public sealed record VacationBalanceDto(Guid EmployeeId, DateOnly AsOfDate, decimal AccruedDays, decimal UsedDays, decimal AvailableDays);

public sealed record VacationTransactionDto(
    Guid Id, Guid EmployeeId, VacationTransactionType Type, decimal Days, DateOnly Date, Guid? PayrollRunId, string? Reason);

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

public sealed record PayStubDownload(Stream Content, string ContentType, string FileName);

public sealed record CostSummaryDto(
    Guid PeriodId,
    string Currency,
    decimal GrossEarnings,
    decimal EmployeeDeductions,
    decimal EmployerContributions,
    decimal StatutoryBenefits,
    decimal NetPay,
    decimal TotalPayrollCost,
    IReadOnlyList<AppliedRateDto> AppliedRates);

/// <summary>Exchange rate captured by a run and used for a USD conversion.</summary>
public sealed record AppliedRateDto(Guid RunId, string FromCurrency, string ToCurrency, decimal Rate, DateOnly RateDate);

public sealed record RepresentativeTotalDto(
    Guid? RepresentativeId,
    string? RepresentativeName,
    decimal GrossEarnings,
    decimal EmployeeDeductions,
    decimal EmployerContributions,
    decimal StatutoryBenefits,
    decimal NetPay,
    decimal TotalPayrollCost);

public sealed record RepresentativeReportDto(
    Guid PeriodId, string Currency, IReadOnlyList<RepresentativeTotalDto> Items, IReadOnlyList<AppliedRateDto> AppliedRates);

public sealed record ReportExport(byte[] Content, string ContentType, string FileName);

public sealed record PayrollReportColumnDto(string Key, string Label, bool IsMonetary);
public sealed record PayrollReportRowDto(
    IReadOnlyList<string?> Labels,
    IReadOnlyList<decimal?> Values);
public sealed record PayrollReportTotalDto(string Label, IReadOnlyList<decimal?> Values);
public sealed record PayrollReportDto(
    string ReportType,
    string Title,
    string CompanyName,
    Guid PeriodId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string Currency,
    decimal? Trm,
    DateOnly? ConversionDate,
    IReadOnlyList<PayrollReportColumnDto> Columns,
    IReadOnlyList<PayrollReportRowDto> Rows,
    IReadOnlyList<PayrollReportTotalDto> Totals);

public sealed record AuditEventDto(
    Guid Id, Guid ActorUserId, string Action, string EntityType, Guid EntityId, DateTime OccurredAtUtc, string? MetadataJson);
