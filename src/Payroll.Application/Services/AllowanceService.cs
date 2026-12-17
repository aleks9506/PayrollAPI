using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Application.Calculation;

namespace Payroll.Application.Services;

public interface IAllowanceService
{
    Task<PagedResult<AllowanceConfigurationDto>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<AllowanceConfigurationDto> CreateConfigurationAsync(Guid companyId, AllowanceConfigurationRequest request, CancellationToken ct);
    Task<AllowanceConfigurationDto> UpdateConfigurationAsync(Guid companyId, Guid id, AllowanceConfigurationRequest request, CancellationToken ct);
    Task DeactivateConfigurationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<int> InitializeDefaultsAsync(Guid companyId, CancellationToken ct);
    Task<EmployeeAllowanceEligibilityDto> GetEligibilityAsync(Guid companyId, Guid employeeId, DateOnly onDate, CancellationToken ct);
    Task<IReadOnlyList<PayrollLine>> CalculateLinesAsync(Guid companyId, PayrollRun run, PayrollPeriod period, IReadOnlyList<Employee> employees,
        IReadOnlyList<PayrollItemDefinition> definitions, string currency, CancellationToken ct);
}

public sealed class AllowanceService(
    ICompanyAccessService access,
    IAllowanceConfigurationRepository configurations,
    IEmployeeRepository employees,
    IPayrollItemDefinitionRepository definitions,
    IPayrollRunRepository runs,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IAllowanceService
{
    private static readonly string[] Codes = ["CO.AUX_TRANSPORTE", "CO.AUX_CONECTIVIDAD"];

    public async Task<PagedResult<AllowanceConfigurationDto>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await configurations.ListAsync(companyId, page, ct)).Map(ToDto);
    }

    public async Task<AllowanceConfigurationDto> CreateConfigurationAsync(Guid companyId, AllowanceConfigurationRequest request, CancellationToken ct) =>
        await SaveAsync(companyId, null, request, ct);

    public async Task<AllowanceConfigurationDto> UpdateConfigurationAsync(Guid companyId, Guid id, AllowanceConfigurationRequest request, CancellationToken ct) =>
        await SaveAsync(companyId, id, request, ct);

    public async Task DeactivateConfigurationAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var configuration = await configurations.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("AllowanceConfiguration", id);
        configuration.Deactivate();
        await audit.RecordAsync(companyId, "AllowanceConfiguration.Deactivated", nameof(AllowanceConfiguration), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<int> InitializeDefaultsAsync(Guid companyId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Administrators, ct);
        var from = new DateOnly(2026, 1, 1);
        const decimal amount = 249095m;
        const decimal minimumWage = 1750905m;
        const string source = "https://www.funcionpublica.gov.co/eva/gestornormativo/norma_pdf.php?i=280148; https://www.alcaldiabogota.gov.co/sisjur/normas/Norma1.jsp?i=191926";
        var created = 0;
        foreach (var type in Enum.GetValues<AllowanceType>())
        {
            if ((await configurations.ListAsync(companyId, new PageRequest(1, PageRequest.MaxPageSize), ct)).Items.Any(x => x.Type == type && x.EffectiveFrom == from)) continue;
            await SaveAsync(companyId, null, new AllowanceConfigurationRequest(type, amount, minimumWage, "COP", from, null, source), ct);
            created++;
        }
        return created;
    }

    public async Task<EmployeeAllowanceEligibilityDto> GetEligibilityAsync(Guid companyId, Guid employeeId, DateOnly onDate, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        var employee = await employees.GetByIdAsync(companyId, employeeId, ct) ?? throw new NotFoundException("Employee", employeeId);
        var available = await configurations.ListEffectiveAsync(companyId, onDate, ct);
        var type = employee.WorkModality is WorkModality.Telework or WorkModality.WorkFromHome
            ? AllowanceType.DigitalConnectivity : AllowanceType.Transportation;
        return AllowanceEligibilityCalculator.Evaluate(employee, available.FirstOrDefault(x => x.Type == type), onDate, onDate);
    }

    public async Task<IReadOnlyList<PayrollLine>> CalculateLinesAsync(
        Guid companyId, PayrollRun run, PayrollPeriod period, IReadOnlyList<Employee> employees,
        IReadOnlyList<PayrollItemDefinition> itemDefinitions, string currency, CancellationToken ct)
    {
        var configurationsForPeriod = await configurations.ListEffectiveAsync(companyId, period.EndDate, ct);
        if (configurationsForPeriod.Count == 0) return [];

        var result = new List<PayrollLine>();
        var definitionByCode = itemDefinitions.Where(x => Codes.Contains(x.Code, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var employee in employees)
        {
            var modalityType = employee.WorkModality is WorkModality.Telework or WorkModality.WorkFromHome
                ? AllowanceType.DigitalConnectivity : AllowanceType.Transportation;
            var configuration = configurationsForPeriod.FirstOrDefault(x => x.Type == modalityType);
            var eligibility = AllowanceEligibilityCalculator.Evaluate(employee, configuration, period.StartDate, period.EndDate);
            if (!eligibility.Eligible || eligibility.AllowanceType is null || eligibility.Amount <= 0) continue;
            var code = eligibility.AllowanceType == AllowanceType.Transportation ? "CO.AUX_TRANSPORTE" : "CO.AUX_CONECTIVIDAD";
            if (!definitionByCode.TryGetValue(code, out var definition)) continue;

            var alreadyPaid = await runs.SumAllowanceForMonthAsync(companyId, employee.Id, Codes, period.EndDate.Year, period.EndDate.Month, run.Id, ct);
            var amount = Math.Max(0m, Math.Min(eligibility.Amount, configuration!.MonthlyAmount - alreadyPaid));
            if (amount <= 0) continue;
            result.Add(new PayrollLine
            {
                CompanyId = companyId, PayrollRunId = run.Id, EmployeeId = employee.Id,
                ItemDefinitionId = definition.Id, Category = definition.Category, Amount = Money.Round(amount),
                CalculationBasis = configuration.MonthlyAmount, Currency = currency,
                CalculationDetailsJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    allowance = code, configuration.Id, configuration.EffectiveFrom, configuration.EffectiveTo,
                    employee.WorkModality, eligibility.Reason, monthlyCap = configuration.MonthlyAmount
                })
            });
        }
        return result;
    }

    private async Task<AllowanceConfigurationDto> SaveAsync(Guid companyId, Guid? id, AllowanceConfigurationRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        if (request.EffectiveTo < request.EffectiveFrom) throw new RequestValidationException(nameof(request.EffectiveTo), "EffectiveTo cannot precede EffectiveFrom.");
        if (request.MonthlyAmount < 0 || request.MinimumWage <= 0) throw new RequestValidationException(nameof(request.MonthlyAmount), "Allowance values are invalid.");
        if (await configurations.OverlapsAsync(companyId, request.Type, request.EffectiveFrom, request.EffectiveTo, id, ct))
            throw new ConflictException("An active allowance configuration overlaps the effective dates.");
        var itemCode = request.Type == AllowanceType.Transportation ? "CO.AUX_TRANSPORTE" : "CO.AUX_CONECTIVIDAD";
        if (!await definitions.AnyWithCodeAsync(companyId, itemCode, ct))
        {
            await definitions.AddAsync(new PayrollItemDefinition
            {
                CompanyId = companyId, Code = itemCode,
                Name = request.Type == AllowanceType.Transportation ? "Transportation allowance" : "Digital connectivity allowance",
                Category = PayrollItemCategory.Earning, CalculationMethod = CalculationMethod.FixedAmount,
                Payer = PayerType.Employer, IsTaxable = false, EffectiveFrom = request.EffectiveFrom
            }, ct);
        }

        AllowanceConfiguration configuration;
        if (id is null)
        {
            configuration = new AllowanceConfiguration { CompanyId = companyId };
            await configurations.AddAsync(configuration, ct);
        }
        else configuration = await configurations.GetByIdAsync(companyId, id.Value, ct) ?? throw new NotFoundException("AllowanceConfiguration", id.Value);
        configuration.Type = request.Type;
        configuration.MonthlyAmount = request.MonthlyAmount;
        configuration.MinimumWage = request.MinimumWage;
        configuration.Currency = request.Currency.Trim().ToUpperInvariant();
        configuration.EffectiveFrom = request.EffectiveFrom;
        configuration.EffectiveTo = request.EffectiveTo;
        configuration.SourceReference = request.SourceReference?.Trim();
        await audit.RecordAsync(companyId, id is null ? "AllowanceConfiguration.Created" : "AllowanceConfiguration.Updated",
            nameof(AllowanceConfiguration), configuration.Id, new { configuration.Type, configuration.EffectiveFrom }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(configuration);
    }

    private static AllowanceConfigurationDto ToDto(AllowanceConfiguration x) =>
        new(x.Id, x.Type, x.MonthlyAmount, x.MinimumWage, x.Currency, x.EffectiveFrom, x.EffectiveTo, x.SourceReference, x.IsActive);
}

public static class AllowanceEligibilityCalculator
{
    public static EmployeeAllowanceEligibilityDto Evaluate(Employee employee, AllowanceConfiguration? configuration, DateOnly from, DateOnly to)
    {
        if (configuration is null) return new(employee.Id, employee.WorkModality, null, false, 0, "No effective allowance configuration exists.");
        var type = employee.WorkModality is WorkModality.Telework or WorkModality.WorkFromHome
            ? AllowanceType.DigitalConnectivity : AllowanceType.Transportation;
        if (employee.EmployerProvidesTransport) return new(employee.Id, employee.WorkModality, null, false, 0, "The employer provides transportation for this period.");
        var threshold = configuration.MinimumWage * 2m;
        var eligible = type == AllowanceType.DigitalConnectivity
            ? employee.BaseSalary < threshold
            : employee.BaseSalary <= threshold;
        if (!eligible) return new(employee.Id, employee.WorkModality, type, false, 0, "The employee does not meet the applicable minimum-wage threshold.");
        var start = from < employee.HireDate ? employee.HireDate : from;
        var end = employee.EndDate is { } employeeEnd && employeeEnd < to ? employeeEnd : to;
        if (end < start) return new(employee.Id, employee.WorkModality, type, false, 0, "The employee was not payable during this period.");
        var amount = 0m;
        for (var month = new DateOnly(start.Year, start.Month, 1); month <= end; month = month.AddMonths(1))
        {
            var monthEnd = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
            var overlapStart = start > month ? start : month;
            var overlapEnd = end < monthEnd ? end : monthEnd;
            if (overlapEnd >= overlapStart)
                amount += configuration.MonthlyAmount * (overlapEnd.DayNumber - overlapStart.DayNumber + 1) / DateTime.DaysInMonth(month.Year, month.Month);
        }
        return new(employee.Id, employee.WorkModality, type, true, Money.Round(amount), "Eligible under the effective configuration and work modality.");
    }
}
