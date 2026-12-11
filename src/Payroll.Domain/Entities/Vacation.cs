using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

public sealed class VacationBalance : CompanyEntity
{
    public Guid EmployeeId { get; init; }
    public DateOnly AsOfDate { get; private set; }
    public decimal AccruedDays { get; private set; }
    public decimal UsedDays { get; private set; }
    public decimal AvailableDays => AccruedDays - UsedDays;

    public void Apply(VacationTransaction transaction)
    {
        switch (transaction.Type)
        {
            case VacationTransactionType.Accrual:
                AccruedDays += transaction.Days;
                break;
            case VacationTransactionType.Use:
                UsedDays += transaction.Days;
                break;
            default:
                // Adjustments add or remove accrued days.
                AccruedDays += transaction.Days;
                break;
        }

        if (transaction.Date > AsOfDate)
        {
            AsOfDate = transaction.Date;
        }
    }
}

public sealed class VacationTransaction : CompanyEntity
{
    public Guid EmployeeId { get; init; }
    public VacationTransactionType Type { get; init; }
    public decimal Days { get; init; }
    public DateOnly Date { get; init; }
    public Guid? PayrollRunId { get; init; }
    public string? Reason { get; init; }
}

/// <summary>Vacation entitlement configuration, effective-dated per company and country.
/// When an employee completes one year of service, they accrue vacation days according to the applicable configuration.</summary>
public sealed class VacationEntitlementConfiguration : CompanyEntity
{
    public required string CountryCode { get; set; }
    public decimal EntitlementDays { get; set; }
    public required string Unit { get; set; } = "working_days";
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; init; }
    public uint RowVersion { get; set; }
}

public sealed class ExchangeRate : CompanyEntity
{
    public required string FromCurrency { get; set; }
    public required string ToCurrency { get; set; }
    /// <summary>Units of <see cref="ToCurrency"/> per one unit of <see cref="FromCurrency"/>.</summary>
    public decimal Rate { get; set; }
    public DateOnly RateDate { get; set; }
    public required string Source { get; set; }
    public uint RowVersion { get; set; }
}

public sealed class PayStub : CompanyEntity
{
    public Guid PayrollRunId { get; init; }
    public Guid EmployeeId { get; init; }
    public required string DocumentReference { get; init; }
    public DateTime GeneratedAtUtc { get; init; }
}

/// <summary>Append-only audit record.</summary>
public sealed class AuditEvent : CompanyEntity
{
    public Guid ActorUserId { get; init; }
    public required string Action { get; init; }
    public required string EntityType { get; init; }
    public Guid EntityId { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public string? MetadataJson { get; init; }
}
