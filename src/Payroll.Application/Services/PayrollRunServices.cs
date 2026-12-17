using System.Text.Json;
using Microsoft.Extensions.Logging;
using Payroll.Application.Abstractions;
using Payroll.Application.Calculation;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface IPayrollRunService
{
    Task<PayrollRunDto> GetByIdAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PagedResult<PayrollRunDto>> ListAsync(Guid companyId, PayrollRunStatus? status, Guid? periodId, PageRequest page, CancellationToken ct);
    Task<PayrollRunDto> CreateAsync(Guid companyId, CreatePayrollRunRequest request, CancellationToken ct);
    Task<PayrollRunDto> CalculateAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PayrollRunDto> SubmitForApprovalAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PayrollRunDto> ReopenAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PayrollRunDto> CloseAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PayrollRunDto> CancelAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PagedResult<PayrollLineDto>> ListLinesAsync(Guid companyId, Guid runId, PageRequest page, CancellationToken ct);
}

public sealed class PayrollRunService(
    ICompanyAccessService access,
    IPayrollRunRepository runs,
    IPayrollPeriodRepository periods,
    IPayScheduleRepository schedules,
    ICompanyRepository companies,
    IEmployeeRepository employees,
    IPayrollItemDefinitionRepository definitions,
    IPayrollRuleRepository rules,
    IPayrollAdjustmentRepository adjustments,
    IExchangeRateRepository exchangeRates,
    IBenefitsRepository benefits,
    IAllowanceService allowances,
    IBenefitAccrualCalculator benefitCalculator,
    IPayrollCalculator calculator,
    IStatutoryPayrollEngine statutory,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<PayrollRunService> logger) : IPayrollRunService
{
    private const string ReportingCurrency = "USD";

    public async Task<PayrollRunDto> GetByIdAsync(Guid companyId, Guid runId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await runs.GetByIdAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId)).ToDto();
    }

    public async Task<PagedResult<PayrollRunDto>> ListAsync(
        Guid companyId, PayrollRunStatus? status, Guid? periodId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await runs.ListAsync(companyId, status, periodId, page, ct)).Map(r => r.ToDto());
    }

    public async Task<PayrollRunDto> CreateAsync(Guid companyId, CreatePayrollRunRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var period = await periods.GetByIdAsync(companyId, request.PayrollPeriodId, ct)
            ?? throw new RequestValidationException(nameof(request.PayrollPeriodId), "The period does not exist in this company.");
        if (period.Status != PayrollPeriodStatus.Open)
        {
            throw new ConflictException("The period is not open.");
        }

        if (await runs.HasActiveRunAsync(companyId, period.Id, ct))
        {
            throw new ConflictException("The period already has a payroll run that is not cancelled.");
        }

        var run = new PayrollRun
        {
            CompanyId = companyId,
            PayrollPeriodId = period.Id,
            RunNumber = await runs.GetNextRunNumberAsync(companyId, period.Id, ct),
            CreatedBy = access.RequireUserId(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };

        await runs.AddAsync(run, ct);
        await audit.RecordAsync(companyId, "PayrollRun.Created", nameof(PayrollRun), run.Id, new { run.PayrollPeriodId, run.RunNumber }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Payroll run {RunId} created for company {CompanyId}", run.Id, companyId);
        return run.ToDto();
    }

    public async Task<PayrollRunDto> CalculateAsync(Guid companyId, Guid runId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var run = await runs.GetForCalculationAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId);
        run.EnsureCanCalculate();
        var period = await periods.GetByIdAsync(companyId, run.PayrollPeriodId, ct) ?? throw new NotFoundException("PayrollPeriod", run.PayrollPeriodId);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        var schedule = await schedules.GetByIdAsync(companyId, period.PayScheduleId, ct) ?? throw new NotFoundException("PaySchedule", period.PayScheduleId);

        var payable = await employees.ListForPayrollAsync(companyId, schedule.Id, period.StartDate, period.EndDate, ct);
        if (payable.Count == 0)
        {
            throw new ConflictException("No payable employees are assigned to the period's pay schedule.");
        }

        var effectiveItems = await definitions.ListEffectiveAsync(companyId, period.EndDate, ct);
        var input = new PayrollCalculationInput(
            run, period, schedule.Frequency, company.BaseCurrency, payable,
            effectiveItems,
            await rules.ListEffectiveAsync(companyId, period.EndDate, ct),
            await adjustments.ListActiveForPeriodAsync(companyId, period.Id, ct));

        var generic = calculator.Calculate(input);

        var benefitLines = await CalculateBenefitLinesAsync(companyId, period.EndDate, payable, generic.Lines, effectiveItems, run, company.BaseCurrency, ct);
        var allowanceLines = await allowances.CalculateLinesAsync(companyId, run, period, payable, effectiveItems, company.BaseCurrency, ct);

        // Null unless an authorized user enabled statutory payroll for this company and country; it throws when configuration is incomplete.
        var statutoryResult = await statutory.CalculateAsync(company, run, period, payable, effectiveItems, generic.Lines, ct);
        var result = new PayrollCalculationResult(
            [.. generic.Lines, .. allowanceLines, .. benefitLines, .. statutoryResult?.Lines ?? []], generic.RulesUsed);

        var rate = await exchangeRates.FindLatestAsync(companyId, company.BaseCurrency, ReportingCurrency, period.PayDate, ct);
        var now = clock.GetUtcNow().UtcDateTime;

        var runRules = result.RulesUsed.Select(r => new PayrollRunRule
        {
            CompanyId = companyId,
            PayrollRunId = run.Id,
            PayrollRuleId = r.Id,
            RuleVersion = r.Version
        });

        run.ApplyCalculation(result.Lines, runRules, BuildSnapshot(input, result, rate, now, statutoryResult), rate, now);

        await audit.RecordAsync(
            companyId,
            "PayrollRun.Calculated",
            nameof(PayrollRun),
            run.Id,
            new
            {
                lineCount = result.Lines.Count,
                statutoryWarnings = statutoryResult?.Warnings ?? []
            },
            ct);
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Payroll run {RunId} calculated with {LineCount} lines", run.Id, result.Lines.Count);
        return run.ToDto();
    }

    private async Task<IReadOnlyList<PayrollLine>> CalculateBenefitLinesAsync(
        Guid companyId, DateOnly date, IReadOnlyList<Employee> employees, IReadOnlyList<PayrollLine> earnings,
        IReadOnlyList<PayrollItemDefinition> effectiveItems,
        PayrollRun run, string currency, CancellationToken ct)
    {
        var configurations = await benefits.ListEffectiveConfigurationsAsync(companyId, date, ct);
        var associations = await benefits.ListEffectiveAssociationsAsync(companyId, date, ct);
        var lines = new List<PayrollLine>();
        foreach (var employee in employees)
        {
            var employeeEarnings = earnings.Where(x => x.EmployeeId == employee.Id && x.Category == PayrollItemCategory.Earning).ToList();
            foreach (var configuration in configurations.Where(x => associations.Any(a => a.EmployeeId == employee.Id && a.BenefitItemId == x.BenefitItemId)))
            {
                var item = await benefits.GetItemAsync(companyId, configuration.BenefitItemId, ct)
                    ?? throw new MissingConfigurationException($"Benefit item {configuration.BenefitItemId} is missing.");
                if (!item.IsActive) continue;
                var definition = await definitions.GetByIdAsync(companyId, item.PayrollItemDefinitionId, ct)
                    ?? throw new MissingConfigurationException($"Payroll item for benefit '{item.Code}' is missing.");
                var basisEarnings = item.Code is "CCF" or "ARL"
                    ? employeeEarnings.Where(x => !IsAllowance(x, effectiveItems)).ToList()
                    : employeeEarnings;
                var amount = benefitCalculator.Calculate(new(
                    employee.Id, employee.BaseSalary, basisEarnings.Sum(x => x.Amount),
                    configuration.Rate, configuration.FixedAmount, configuration.CalculationMethod, configuration.CalculationBase));
                lines.Add(new PayrollLine
                {
                    CompanyId = companyId, PayrollRunId = run.Id, EmployeeId = employee.Id,
                    ItemDefinitionId = definition.Id, Category = definition.Category, Amount = amount,
                    Rate = configuration.CalculationMethod == BenefitCalculationMethod.PercentageOfBase ? configuration.Rate : null,
                    CalculationBasis = configuration.CalculationBase == BenefitCalculationBase.BaseSalary ? employee.BaseSalary : basisEarnings.Sum(x => x.Amount),
                    Currency = currency,
                    CalculationDetailsJson = JsonSerializer.Serialize(new { benefit = item.Code, configuration.Id, configuration.EffectiveFrom, configuration.EffectiveTo })
                });
            }
        }

        var riskAssignments = await benefits.ListEffectiveEmployeeRiskClassesAsync(companyId, date, ct);
        foreach (var assignment in riskAssignments.Where(x => employees.Any(e => e.Id == x.EmployeeId)))
        {
            var risk = await benefits.GetRiskClassAsync(companyId, assignment.ArlRiskClassId, ct)
                ?? throw new MissingConfigurationException($"ARL risk class {assignment.ArlRiskClassId} is missing.");
            if (!risk.IsActive) continue;
            var item = await benefits.GetItemAsync(companyId, risk.BenefitItemId, ct)
                ?? throw new MissingConfigurationException($"ARL benefit item for risk class '{risk.Code}' is missing.");
            if (!item.IsActive) continue;
            var definition = await definitions.GetByIdAsync(companyId, item.PayrollItemDefinitionId, ct)
                ?? throw new MissingConfigurationException($"Payroll item for ARL benefit '{item.Code}' is missing.");
            var employee = employees.First(e => e.Id == assignment.EmployeeId);
            var basis = earnings.Where(x => x.EmployeeId == employee.Id && x.Category == PayrollItemCategory.Earning).Sum(x => x.Amount);
            lines.Add(new PayrollLine
            {
                CompanyId = companyId, PayrollRunId = run.Id, EmployeeId = employee.Id,
                ItemDefinitionId = definition.Id, Category = definition.Category, Amount = Math.Round(basis * risk.Rate / 100m, 2, MidpointRounding.AwayFromZero),
                Rate = risk.Rate, CalculationBasis = basis, Currency = currency,
                CalculationDetailsJson = JsonSerializer.Serialize(new { arl = risk.Code, risk.Id, risk.SourceReference, assignment.EffectiveFrom, assignment.EffectiveTo })
            });
        }
        return lines;
    }

    private static bool IsAllowance(PayrollLine line, IReadOnlyList<PayrollItemDefinition> definitions) =>
        definitions.Any(d => d.Id == line.ItemDefinitionId
            && d.Code is "CO.AUX_TRANSPORTE" or "CO.AUX_CONECTIVIDAD");

    public Task<PayrollRunDto> SubmitForApprovalAsync(Guid companyId, Guid runId, CancellationToken ct) =>
        TransitionAsync(companyId, runId, CompanyRoles.PayrollOperations, "Submitted", (run, _) => run.Submit(), ct);

    public Task<PayrollRunDto> ReopenAsync(Guid companyId, Guid runId, CancellationToken ct) =>
        TransitionAsync(companyId, runId, CompanyRoles.Administrators, "Reopened", (run, _) => run.Reopen(), ct);

    public Task<PayrollRunDto> CloseAsync(Guid companyId, Guid runId, CancellationToken ct) =>
        TransitionAsync(companyId, runId, CompanyRoles.PayrollOperations, "Closed", (run, now) => run.Close(now), ct);

    public Task<PayrollRunDto> CancelAsync(Guid companyId, Guid runId, CancellationToken ct) =>
        TransitionAsync(companyId, runId, CompanyRoles.PayrollOperations, "Cancelled", (run, _) => run.Cancel(), ct);

    public async Task<PagedResult<PayrollLineDto>> ListLinesAsync(Guid companyId, Guid runId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        _ = await runs.GetByIdAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId);
        return (await runs.ListLinesAsync(companyId, runId, page, ct)).Map(l => l.ToDto());
    }

    private async Task<PayrollRunDto> TransitionAsync(
        Guid companyId, Guid runId, IReadOnlyCollection<CompanyRole> roles, string outcome, Action<PayrollRun, DateTime> apply, CancellationToken ct)
    {
        await access.RequireAsync(companyId, roles, ct);
        var run = await runs.GetForTransitionAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId);

        var from = run.Status;
        apply(run, clock.GetUtcNow().UtcDateTime);

        await audit.RecordAsync(companyId, $"PayrollRun.{outcome}", nameof(PayrollRun), run.Id, new { from, to = run.Status }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Payroll run {RunId} moved {From} -> {To}", run.Id, from, run.Status);
        return run.ToDto();
    }

    private static string BuildSnapshot(
        PayrollCalculationInput input, PayrollCalculationResult result, ExchangeRate? rate, DateTime calculatedAtUtc, StatutoryCalculation? statutoryResult)
    {
        var usedItemIds = result.Lines.Select(l => l.ItemDefinitionId).ToHashSet();
        var snapshot = new
        {
            calculatedAtUtc,
            period = new { input.Period.Id, input.Period.StartDate, input.Period.EndDate, input.Period.PayDate },
            frequency = input.Frequency,
            baseCurrency = input.BaseCurrency,
            employeeCount = input.Employees.Count,
            rules = result.RulesUsed.Select(r => new
            {
                r.Id,
                r.RuleType,
                r.Version,
                r.SourceReference,
                r.EffectiveFrom,
                r.EffectiveTo,
                parameters = JsonDocument.Parse(r.ParametersJson).RootElement.Clone()
            }),
            itemDefinitions = input.ItemDefinitions
                .Where(i => usedItemIds.Contains(i.Id))
                .Select(i => new { i.Id, i.Code, i.Category, i.CalculationMethod, i.Payer }),
            benefits = result.Lines
                .Where(l => l.Category is PayrollItemCategory.EmployerContribution or PayrollItemCategory.StatutoryBenefit)
                .Select(l => new { l.EmployeeId, l.ItemDefinitionId, l.Amount, l.Rate, l.CalculationBasis, l.CalculationDetailsJson }),
            exchangeRate = rate is null ? null : new { rate.Id, rate.FromCurrency, rate.ToCurrency, rate.Rate, rate.RateDate, rate.Source },
            statutory = statutoryResult?.Snapshot
        };

        return JsonSerializer.Serialize(snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}

public interface IApprovalService
{
    Task<IReadOnlyList<ApprovalDto>> ListByRunAsync(Guid companyId, Guid runId, CancellationToken ct);
    Task<PayrollRunDto> ApproveAsync(Guid companyId, Guid runId, ApprovalCommandRequest request, CancellationToken ct);
    Task<PayrollRunDto> RejectAsync(Guid companyId, Guid runId, ApprovalCommandRequest request, CancellationToken ct);
}

public sealed class ApprovalService(
    ICompanyAccessService access,
    IPayrollRunRepository runs,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ApprovalService> logger) : IApprovalService
{
    public async Task<IReadOnlyList<ApprovalDto>> ListByRunAsync(Guid companyId, Guid runId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        _ = await runs.GetByIdAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId);
        return [.. (await runs.ListApprovalsAsync(companyId, runId, ct)).Select(a => a.ToDto())];
    }

    public Task<PayrollRunDto> ApproveAsync(Guid companyId, Guid runId, ApprovalCommandRequest request, CancellationToken ct) =>
        DecideAsync(companyId, runId, "Approved", (run, user, now) => run.Approve(user, request.Comment, now), ct);

    public Task<PayrollRunDto> RejectAsync(Guid companyId, Guid runId, ApprovalCommandRequest request, CancellationToken ct) =>
        DecideAsync(companyId, runId, "Rejected", (run, user, now) => run.Reject(user, request.Comment, now), ct);

    private async Task<PayrollRunDto> DecideAsync(
        Guid companyId, Guid runId, string outcome, Action<PayrollRun, Guid, DateTime> decide, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Approvers, ct);
        var run = await runs.GetForTransitionAsync(companyId, runId, ct) ?? throw new NotFoundException("PayrollRun", runId);

        var from = run.Status;
        decide(run, membership.UserId, clock.GetUtcNow().UtcDateTime);

        await audit.RecordAsync(companyId, $"PayrollRun.{outcome}", nameof(PayrollRun), run.Id, new { from, to = run.Status }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Payroll run {RunId} {Outcome} by {ActorId}", run.Id, outcome, membership.UserId);
        return run.ToDto();
    }
}
