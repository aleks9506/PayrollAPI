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
