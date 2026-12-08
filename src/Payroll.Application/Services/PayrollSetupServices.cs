using System.Text.Json;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface IPayrollPeriodService
{
    Task<PayrollPeriodDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollPeriodDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<PayrollPeriodDto> CreateAsync(Guid companyId, PayrollPeriodRequest request, CancellationToken ct);
    Task<PayrollPeriodDto> UpdateAsync(Guid companyId, Guid id, PayrollPeriodRequest request, CancellationToken ct);
    Task CancelAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class PayrollPeriodService(
    ICompanyAccessService access,
    IPayrollPeriodRepository periods,
    IPayScheduleRepository schedules,
    IPayrollRunRepository runs,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IPayrollPeriodService
{
    public async Task<PayrollPeriodDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await periods.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollPeriod", id)).ToDto();
    }

    public async Task<PagedResult<PayrollPeriodDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await periods.ListAsync(companyId, page, ct)).Map(p => p.ToDto());
    }

    public async Task<PayrollPeriodDto> CreateAsync(Guid companyId, PayrollPeriodRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var schedule = await schedules.GetByIdAsync(companyId, request.PayScheduleId, ct)
            ?? throw new RequestValidationException(nameof(request.PayScheduleId), "The pay schedule does not exist in this company.");
        if (!schedule.IsActive)
        {
            throw new ConflictException("The pay schedule is inactive.");
        }

        if (await periods.OverlapsAsync(companyId, request.PayScheduleId, request.StartDate, request.EndDate, null, ct))
        {
            throw new ConflictException("The period overlaps an existing period for this pay schedule.");
        }

        var period = Build(companyId, request);
        await periods.AddAsync(period, ct);
        await audit.RecordAsync(companyId, "PayrollPeriod.Created", nameof(PayrollPeriod), period.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return period.ToDto();
    }

    public async Task<PayrollPeriodDto> UpdateAsync(Guid companyId, Guid id, PayrollPeriodRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var period = await periods.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollPeriod", id);

        if (period.PayScheduleId != request.PayScheduleId)
        {
            throw new RequestValidationException(nameof(request.PayScheduleId), "The pay schedule of an existing period cannot change.");
        }

        if (await runs.AnyRunAsync(companyId, id, ct))
        {
            throw new ConflictException("A period that already has payroll runs cannot be modified.");
        }

        if (await periods.OverlapsAsync(companyId, period.PayScheduleId, request.StartDate, request.EndDate, id, ct))
        {
            throw new ConflictException("The period overlaps an existing period for this pay schedule.");
        }

        period.SetDates(request.StartDate, request.EndDate, request.PayDate);
        await audit.RecordAsync(companyId, "PayrollPeriod.Updated", nameof(PayrollPeriod), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return period.ToDto();
    }

    public async Task CancelAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var period = await periods.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollPeriod", id);

        if (await runs.AnyRunAsync(companyId, id, ct))
        {
            throw new ConflictException("A period already used in a payroll run cannot be deleted.");
        }

        period.Cancel();
        await audit.RecordAsync(companyId, "PayrollPeriod.Cancelled", nameof(PayrollPeriod), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static PayrollPeriod Build(Guid companyId, PayrollPeriodRequest r) =>
        PayrollPeriod.Create(companyId, r.PayScheduleId, r.StartDate, r.EndDate, r.PayDate);
}

public interface IPayrollItemDefinitionService
{
    Task<PayrollItemDefinitionDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollItemDefinitionDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<PayrollItemDefinitionDto> CreateAsync(Guid companyId, PayrollItemDefinitionRequest request, CancellationToken ct);
    Task<PayrollItemDefinitionDto> UpdateAsync(Guid companyId, Guid id, PayrollItemDefinitionRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class PayrollItemDefinitionService(
    ICompanyAccessService access,
    IPayrollItemDefinitionRepository definitions,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IPayrollItemDefinitionService
{
    public async Task<PayrollItemDefinitionDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await definitions.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollItemDefinition", id)).ToDto();
    }

    public async Task<PagedResult<PayrollItemDefinitionDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await definitions.ListAsync(companyId, page, ct)).Map(d => d.ToDto());
    }

    public async Task<PayrollItemDefinitionDto> CreateAsync(Guid companyId, PayrollItemDefinitionRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        await ValidateAsync(companyId, request, null, ct);

        var definition = new PayrollItemDefinition { CompanyId = companyId, Code = request.Code.Trim().ToUpperInvariant(), Name = request.Name.Trim() };
        Apply(definition, request);
        await definitions.AddAsync(definition, ct);
        await audit.RecordAsync(companyId, "PayrollItemDefinition.Created", nameof(PayrollItemDefinition), definition.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return definition.ToDto();
    }

    public async Task<PayrollItemDefinitionDto> UpdateAsync(Guid companyId, Guid id, PayrollItemDefinitionRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var definition = await definitions.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollItemDefinition", id);
        await ValidateAsync(companyId, request, id, ct);

        definition.Code = request.Code.Trim().ToUpperInvariant();
        definition.Name = request.Name.Trim();
        Apply(definition, request);
        await audit.RecordAsync(companyId, "PayrollItemDefinition.Updated", nameof(PayrollItemDefinition), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return definition.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var definition = await definitions.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollItemDefinition", id);
        definition.IsActive = false;
        await audit.RecordAsync(companyId, "PayrollItemDefinition.Deactivated", nameof(PayrollItemDefinition), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static void Apply(PayrollItemDefinition d, PayrollItemDefinitionRequest r)
    {
        d.Category = r.Category;
        d.CalculationMethod = r.CalculationMethod;
        d.Payer = r.Payer;
        d.IsTaxable = r.IsTaxable;
        d.EffectiveFrom = r.EffectiveFrom;
        d.EffectiveTo = r.EffectiveTo;
    }

    private async Task ValidateAsync(Guid companyId, PayrollItemDefinitionRequest r, Guid? excludeId, CancellationToken ct)
    {
        if (r.EffectiveTo is not null && r.EffectiveTo < r.EffectiveFrom)
        {
            throw new RequestValidationException(nameof(r.EffectiveTo), "EffectiveTo cannot precede EffectiveFrom.");
        }

        if (await definitions.CodeExistsAsync(companyId, r.Code.Trim().ToUpperInvariant(), r.EffectiveFrom, excludeId, ct))
        {
            throw new ConflictException("An item definition with this code and effective date already exists.");
        }
    }
}

public interface IPayrollRuleService
{
    Task<PayrollRuleDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollRuleDto>> ListAsync(Guid companyId, string? ruleType, PageRequest page, CancellationToken ct);
    Task<PayrollRuleDto> CreateVersionAsync(Guid companyId, PayrollRuleRequest request, CancellationToken ct);
    Task<PayrollRuleDto> UpdateDraftAsync(Guid companyId, Guid id, PayrollRuleRequest request, CancellationToken ct);
    Task<PayrollRuleDto> PublishAsync(Guid companyId, Guid id, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class PayrollRuleService(
    ICompanyAccessService access,
    IPayrollRuleRepository rules,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IPayrollRuleService
{
    public async Task<PayrollRuleDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await rules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollRule", id)).ToDto();
    }

    public async Task<PagedResult<PayrollRuleDto>> ListAsync(Guid companyId, string? ruleType, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await rules.ListAsync(companyId, ruleType, page, ct)).Map(r => r.ToDto());
    }

    public async Task<PayrollRuleDto> CreateVersionAsync(Guid companyId, PayrollRuleRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        Validate(request);

        var ruleType = request.RuleType.Trim();
        var rule = new PayrollRule
        {
            CompanyId = companyId,
            RuleType = ruleType,
            ParametersJson = request.ParametersJson,
            Version = await rules.GetLatestVersionAsync(companyId, ruleType, ct) + 1
        };
        Apply(rule, request);

        await rules.AddAsync(rule, ct);
        await audit.RecordAsync(companyId, "PayrollRule.VersionCreated", nameof(PayrollRule), rule.Id, new { rule.RuleType, rule.Version }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rule.ToDto();
    }

    public async Task<PayrollRuleDto> UpdateDraftAsync(Guid companyId, Guid id, PayrollRuleRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var rule = await rules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollRule", id);
        if (!rule.IsDraft)
        {
            throw new ConflictException("Published rule versions are immutable; create a new version instead.");
        }

        Validate(request);
        if (!string.Equals(rule.RuleType, request.RuleType.Trim(), StringComparison.Ordinal))
        {
            throw new RequestValidationException(nameof(request.RuleType), "The rule type of an existing version cannot change.");
        }

        rule.ParametersJson = request.ParametersJson;
        Apply(rule, request);
        await audit.RecordAsync(companyId, "PayrollRule.DraftUpdated", nameof(PayrollRule), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rule.ToDto();
    }

    public async Task<PayrollRuleDto> PublishAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var rule = await rules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollRule", id);

        try
        {
            rule.Publish();
        }
        catch (DomainException ex)
        {
            throw new ConflictException(ex.Message);
        }

        await audit.RecordAsync(companyId, "PayrollRule.Published", nameof(PayrollRule), id, new { rule.RuleType, rule.Version }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rule.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var rule = await rules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollRule", id);

        if (await rules.IsUsedByRunAsync(companyId, id, ct))
        {
            throw new ConflictException("A rule already used in a payroll run cannot be removed.");
        }

        rule.Deactivate();
        await audit.RecordAsync(companyId, "PayrollRule.Deactivated", nameof(PayrollRule), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static void Apply(PayrollRule rule, PayrollRuleRequest request)
    {
        rule.CountryCode = request.CountryCode.ToUpperInvariant();
        rule.EffectiveFrom = request.EffectiveFrom;
        rule.EffectiveTo = request.EffectiveTo;
        rule.SourceReference = request.SourceReference;
    }

    private static void Validate(PayrollRuleRequest request)
    {
        if (request.EffectiveTo is not null && request.EffectiveTo < request.EffectiveFrom)
        {
            throw new RequestValidationException(nameof(request.EffectiveTo), "EffectiveTo cannot precede EffectiveFrom.");
        }

        try
        {
            using var _ = JsonDocument.Parse(request.ParametersJson);
        }
        catch (JsonException)
        {
            throw new RequestValidationException(nameof(request.ParametersJson), "ParametersJson must be valid JSON.");
        }
    }
}

public interface IPayrollAdjustmentService
{
    Task<PayrollAdjustmentDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayrollAdjustmentDto>> ListAsync(Guid companyId, Guid? periodId, PageRequest page, CancellationToken ct);
    Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, PayrollAdjustmentRequest request, CancellationToken ct);
    Task<PayrollAdjustmentDto> UpdateAsync(Guid companyId, Guid id, PayrollAdjustmentRequest request, CancellationToken ct);
    Task CancelAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class PayrollAdjustmentService(
    ICompanyAccessService access,
    IPayrollAdjustmentRepository adjustments,
    IPayrollPeriodRepository periods,
    IPayrollRunRepository runs,
    IEmployeeRepository employees,
    IPayrollItemDefinitionRepository definitions,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IPayrollAdjustmentService
{
    public async Task<PayrollAdjustmentDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await adjustments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollAdjustment", id)).ToDto();
    }

    public async Task<PagedResult<PayrollAdjustmentDto>> ListAsync(Guid companyId, Guid? periodId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await adjustments.ListAsync(companyId, periodId, page, ct)).Map(a => a.ToDto());
    }

    public async Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, PayrollAdjustmentRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        await ValidateAsync(companyId, request, ct);

        var adjustment = new PayrollAdjustment
        {
            CompanyId = companyId,
            EmployeeId = request.EmployeeId,
            PayrollPeriodId = request.PayrollPeriodId,
            ItemDefinitionId = request.ItemDefinitionId,
            Amount = request.Amount,
            Reason = request.Reason.Trim(),
            CreatedBy = access.RequireUserId(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        await adjustments.AddAsync(adjustment, ct);
        await audit.RecordAsync(companyId, "PayrollAdjustment.Created", nameof(PayrollAdjustment), adjustment.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment.ToDto();
    }

    public async Task<PayrollAdjustmentDto> UpdateAsync(Guid companyId, Guid id, PayrollAdjustmentRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var adjustment = await adjustments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollAdjustment", id);
        await EnsureEditableAsync(companyId, adjustment, ct);

        if (adjustment.IsManaged)
        {
            throw new ConflictException("This adjustment belongs to a dedicated workflow (commission or holiday premium); use that workflow or cancel and recreate it.");
        }

        if (request.EmployeeId != adjustment.EmployeeId || request.PayrollPeriodId != adjustment.PayrollPeriodId)
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "Employee and period of an adjustment cannot change; cancel and recreate it.");
        }

        await ValidateAsync(companyId, request, ct);
        adjustment.ItemDefinitionId = request.ItemDefinitionId;
        adjustment.Amount = request.Amount;
        adjustment.Reason = request.Reason.Trim();
        await audit.RecordAsync(companyId, "PayrollAdjustment.Updated", nameof(PayrollAdjustment), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment.ToDto();
    }

    public async Task CancelAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var adjustment = await adjustments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PayrollAdjustment", id);
        await EnsureEditableAsync(companyId, adjustment, ct);

        adjustment.Cancel();
        await audit.RecordAsync(companyId, "PayrollAdjustment.Cancelled", nameof(PayrollAdjustment), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureEditableAsync(Guid companyId, PayrollAdjustment adjustment, CancellationToken ct)
    {
        if (adjustment.IsCancelled)
        {
            throw new ConflictException("The adjustment is already cancelled.");
        }

        if (await runs.IsPeriodLockedAsync(companyId, adjustment.PayrollPeriodId, ct))
        {
            throw new ConflictException("The period has a submitted, approved, or closed run; adjustments are locked.");
        }
    }

    private async Task ValidateAsync(Guid companyId, PayrollAdjustmentRequest request, CancellationToken ct)
    {
        if (request.Amount <= 0)
        {
            throw new RequestValidationException(nameof(request.Amount), "Amount must be positive; the item category determines its effect.");
        }

        var period = await periods.GetByIdAsync(companyId, request.PayrollPeriodId, ct)
            ?? throw new RequestValidationException(nameof(request.PayrollPeriodId), "The period does not exist in this company.");
        if (period.Status != PayrollPeriodStatus.Open)
        {
            throw new ConflictException("The period is not open.");
        }

        if (await runs.IsPeriodLockedAsync(companyId, request.PayrollPeriodId, ct))
        {
            throw new ConflictException("The period has a submitted, approved, or closed run; adjustments are locked.");
        }

        if (await employees.GetByIdAsync(companyId, request.EmployeeId, ct) is null)
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "The employee does not exist in this company.");
        }

        var definition = await definitions.GetByIdAsync(companyId, request.ItemDefinitionId, ct)
            ?? throw new RequestValidationException(nameof(request.ItemDefinitionId), "The item definition does not exist in this company.");
        if (definition.CalculationMethod != CalculationMethod.FixedAmount || !definition.IsEffectiveOn(period.EndDate))
        {
            throw new RequestValidationException(nameof(request.ItemDefinitionId), "The item must be an active fixed-amount item effective in the period.");
        }
    }
}
