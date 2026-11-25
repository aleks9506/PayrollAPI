using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// Payroll run aggregate. Status can only change through explicit commands; closed runs, their lines,
/// snapshot and approvals are immutable.
/// </summary>
public sealed class PayrollRun : CompanyEntity
{
    private readonly List<PayrollLine> _lines = [];
    private readonly List<Approval> _approvals = [];
    private readonly List<PayrollRunRule> _rules = [];

    public Guid PayrollPeriodId { get; init; }
    public int RunNumber { get; init; }
    public PayrollRunStatus Status { get; private set; } = PayrollRunStatus.Draft;
    public Guid CreatedBy { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? CalculatedAtUtc { get; private set; }
    public DateTime? ApprovedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public string? CalculationSnapshotJson { get; private set; }

    // COP -> USD rate captured at calculation time so reports preserve the rate and date used.
    public Guid? UsdExchangeRateId { get; private set; }
    public decimal? UsdExchangeRate { get; private set; }
    public DateOnly? UsdExchangeRateDate { get; private set; }

    public uint RowVersion { get; set; }

    public IReadOnlyCollection<PayrollLine> Lines => _lines;
    public IReadOnlyCollection<Approval> Approvals => _approvals;
    public IReadOnlyCollection<PayrollRunRule> Rules => _rules;

    public bool IsActive => Status is not (PayrollRunStatus.Closed or PayrollRunStatus.Cancelled);

    public void EnsureCanCalculate() =>
        Require(Status is PayrollRunStatus.Draft or PayrollRunStatus.Calculated, "calculate");

    public void ApplyCalculation(
        IEnumerable<PayrollLine> lines,
        IEnumerable<PayrollRunRule> rules,
        string snapshotJson,
        ExchangeRate? usdRate,
        DateTime utcNow)
    {
        EnsureCanCalculate();

        _lines.Clear();
        _lines.AddRange(lines);
        _rules.Clear();
        _rules.AddRange(rules);
        CalculationSnapshotJson = snapshotJson;
        UsdExchangeRateId = usdRate?.Id;
        UsdExchangeRate = usdRate?.Rate;
        UsdExchangeRateDate = usdRate?.RateDate;
        CalculatedAtUtc = utcNow;
        Status = PayrollRunStatus.Calculated;
    }

    public void Submit()
    {
        Require(Status == PayrollRunStatus.Calculated, "submit");
        Status = PayrollRunStatus.Submitted;
    }

    public void Approve(Guid approverUserId, string? comment, DateTime utcNow)
    {
        Require(Status == PayrollRunStatus.Submitted, "approve");
        _approvals.Add(NewApproval(approverUserId, ApprovalDecision.Approved, comment, utcNow));
        ApprovedAtUtc = utcNow;
        Status = PayrollRunStatus.Approved;
    }

    public void Reject(Guid approverUserId, string? comment, DateTime utcNow)
    {
        Require(Status == PayrollRunStatus.Submitted, "reject");
        _approvals.Add(NewApproval(approverUserId, ApprovalDecision.Rejected, comment, utcNow));
        Status = PayrollRunStatus.Rejected;
    }

    public void Close(DateTime utcNow)
    {
        Require(Status == PayrollRunStatus.Approved, "close");
        ClosedAtUtc = utcNow;
        Status = PayrollRunStatus.Closed;
    }

    public void Cancel()
    {
        Require(IsActive, "cancel");
        Status = PayrollRunStatus.Cancelled;
    }

    /// <summary>Authorized reopen: returns a rejected or approved (not yet closed) run to draft for recalculation.</summary>
    public void Reopen()
    {
        Require(Status is PayrollRunStatus.Rejected or PayrollRunStatus.Approved, "reopen");
        ApprovedAtUtc = null;
        Status = PayrollRunStatus.Draft;
    }

    private Approval NewApproval(Guid approverUserId, ApprovalDecision decision, string? comment, DateTime utcNow) => new()
    {
        CompanyId = CompanyId,
        PayrollRunId = Id,
        ApproverUserId = approverUserId,
        Decision = decision,
        Comment = comment,
        DecidedAtUtc = utcNow
    };

    private void Require(bool condition, string action)
    {
        if (!condition)
        {
            throw new InvalidStateTransitionException(nameof(PayrollRun), Status.ToString(), action);
        }
    }
}

public sealed class PayrollLine : CompanyEntity
{
    public Guid PayrollRunId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid ItemDefinitionId { get; init; }
    public PayrollItemCategory Category { get; init; }
    public decimal? Quantity { get; init; }
    public decimal? Rate { get; init; }
    public decimal? CalculationBasis { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public string? CalculationDetailsJson { get; init; }
}

/// <summary>Rule version used by a run's calculation; prevents deleting rules that influenced payroll.</summary>
public sealed class PayrollRunRule : CompanyEntity
{
    public Guid PayrollRunId { get; init; }
    public Guid PayrollRuleId { get; init; }
    public int RuleVersion { get; init; }
}

public sealed class Approval : CompanyEntity
{
    public Guid PayrollRunId { get; init; }
    public Guid ApproverUserId { get; init; }
    public ApprovalDecision Decision { get; init; }
    public string? Comment { get; init; }
    public DateTime DecidedAtUtc { get; init; }
}
