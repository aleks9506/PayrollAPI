using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Countries;
using Payroll.Application.Mapping;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

/// <summary>Validation and pay-item provisioning shared by the dedicated adjustment workflows.</summary>
public sealed class AdjustmentWorkflowSupport(
    IPayrollPeriodRepository periods,
    IPayrollRunRepository runs,
    IEmployeeRepository employees,
    IPayrollItemDefinitionRepository definitions,
    IAuditService audit)
{
    public const string LockedMessage = "The period has a submitted, approved, or closed run; adjustments are locked.";

    /// <summary>Loads the company's period and employee and verifies the period accepts adjustments.</summary>
    public async Task<(PayrollPeriod Period, Employee Employee)> LoadAsync(
        Guid companyId, Guid employeeId, Guid periodId, CancellationToken ct)
    {
        var period = await periods.GetByIdAsync(companyId, periodId, ct)
            ?? throw new RequestValidationException("PayrollPeriodId", "The period does not exist in this company.");
        await EnsurePeriodAcceptsAdjustmentsAsync(companyId, period, ct);

        var employee = await employees.GetByIdAsync(companyId, employeeId, ct)
            ?? throw new RequestValidationException("EmployeeId", "The employee does not exist in this company.");
        return (period, employee);
    }

    public async Task EnsurePeriodAcceptsAdjustmentsAsync(Guid companyId, PayrollPeriod period, CancellationToken ct)
    {
        if (period.Status != PayrollPeriodStatus.Open)
        {
            throw new ConflictException("The period is not open.");
        }

        if (await runs.IsPeriodLockedAsync(companyId, period.Id, ct))
        {
            throw new ConflictException(LockedMessage);
        }
    }

    public static void RequireDateInPeriod(PayrollPeriod period, DateOnly date, string field, string label)
    {
        if (date < period.StartDate || date > period.EndDate)
        {
            throw new RequestValidationException(field, $"The {label} must fall within the payroll period ({period.StartDate:yyyy-MM-dd} to {period.EndDate:yyyy-MM-dd}).");
        }
    }

    /// <summary>
    /// Returns the company's earning item for the code, creating it (fixed amount, effective from the period start) the first time
    /// it is needed. An item with the code that is not effective for the period is never duplicated; it must be fixed by the company.
    /// </summary>
    public async Task<PayrollItemDefinition> EnsureItemAsync(
        Guid companyId, string code, string name, PayrollPeriod period, CancellationToken ct)
    {
        var effective = await definitions.ListEffectiveAsync(companyId, period.EndDate, ct);
        var existing = effective.Where(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.EffectiveFrom).FirstOrDefault();
        if (existing is not null)
        {
            if (existing.Category != PayrollItemCategory.Earning || existing.CalculationMethod != CalculationMethod.FixedAmount)
            {
                throw new ConflictException($"Pay item '{code}' must be a fixed-amount earning to be used by this workflow.");
            }

            return existing;
        }

        if (await definitions.AnyWithCodeAsync(companyId, code, ct))
        {
            throw new ConflictException($"Pay item '{code}' exists but is not effective for the period ending {period.EndDate:yyyy-MM-dd}. Adjust its effective dates in Payroll items.");
        }

        var definition = new PayrollItemDefinition
        {
            CompanyId = companyId,
            Code = code,
            Name = name,
            Category = PayrollItemCategory.Earning,
            CalculationMethod = CalculationMethod.FixedAmount,
            Payer = PayerType.Employer,
            IsTaxable = null,
            EffectiveFrom = period.StartDate,
            IsActive = true
        };
        await definitions.AddAsync(definition, ct);
        await audit.RecordAsync(companyId, "PayrollItemDefinition.Created", nameof(PayrollItemDefinition), definition.Id, new { code, provisioned = true }, ct);
        return definition;
    }
}

public interface ICommissionService
{
    Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, CommissionRequest request, CancellationToken ct);
    Task<PayrollAdjustmentDto> UpdateAsync(Guid companyId, Guid id, CommissionRequest request, CancellationToken ct);
}

/// <summary>
/// Manual commissions: a period-specific earning adjustment named 'Comisiones'. The employee's contractual base salary is never touched,
/// and whether commissions count toward a statutory contribution base is decided only by the company's classification configuration.
/// </summary>
public sealed class CommissionService(
    ICompanyAccessService access,
    AdjustmentWorkflowSupport support,
    IPayrollAdjustmentRepository adjustments,
    IPayrollPeriodRepository periods,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommissionService
{
    private const decimal MaxAmount = 9_999_999_999_999m;

    public async Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, CommissionRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        ValidateAmount(request.Amount);

        var (period, employee) = await support.LoadAsync(companyId, request.EmployeeId, request.PayrollPeriodId, ct);
        if (!employee.IsPayableDuring(period.StartDate, period.EndDate))
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "The employee is not payable in this period.");
        }

        AdjustmentWorkflowSupport.RequireDateInPeriod(period, request.CommissionDate, nameof(request.CommissionDate), "commission date");
        var item = await support.EnsureItemAsync(companyId, AdjustmentItemCodes.Commission, AdjustmentItemCodes.CommissionName, period, ct);

        var adjustment = new PayrollAdjustment
        {
            CompanyId = companyId,
            EmployeeId = request.EmployeeId,
            PayrollPeriodId = period.Id,
            ItemDefinitionId = item.Id,
            Amount = request.Amount,
            Reason = ReasonOrDefault(request.Reason),
            Source = AdjustmentSources.Commission,
            EventDate = request.CommissionDate,
            CreatedBy = access.RequireUserId(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        await adjustments.AddAsync(adjustment, ct);
        await audit.RecordAsync(companyId, "PayrollAdjustment.CommissionCreated", nameof(PayrollAdjustment), adjustment.Id,
            new { adjustment.EmployeeId, adjustment.PayrollPeriodId, adjustment.EventDate }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment.ToDto();
    }

    public async Task<PayrollAdjustmentDto> UpdateAsync(Guid companyId, Guid id, CommissionRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var adjustment = await adjustments.GetByIdAsync(companyId, id, ct);
        if (adjustment is not { Source: AdjustmentSources.Commission })
        {
            throw new NotFoundException("Commission", id);
        }

        if (adjustment.IsCancelled)
        {
            throw new ConflictException("The commission is already cancelled.");
        }

        if (request.EmployeeId != adjustment.EmployeeId || request.PayrollPeriodId != adjustment.PayrollPeriodId)
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "Employee and period of a commission cannot change; cancel and recreate it.");
        }

        ValidateAmount(request.Amount);
        var period = await periods.GetByIdAsync(companyId, adjustment.PayrollPeriodId, ct)
            ?? throw new NotFoundException("PayrollPeriod", adjustment.PayrollPeriodId);
        await support.EnsurePeriodAcceptsAdjustmentsAsync(companyId, period, ct);
        AdjustmentWorkflowSupport.RequireDateInPeriod(period, request.CommissionDate, nameof(request.CommissionDate), "commission date");

        adjustment.Amount = request.Amount;
        adjustment.EventDate = request.CommissionDate;
        adjustment.Reason = ReasonOrDefault(request.Reason);
        await audit.RecordAsync(companyId, "PayrollAdjustment.CommissionUpdated", nameof(PayrollAdjustment), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment.ToDto();
    }

    private static string ReasonOrDefault(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? AdjustmentItemCodes.CommissionName : reason.Trim();

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0 || amount > MaxAmount || decimal.Round(amount, 2) != amount)
        {
            throw new RequestValidationException(nameof(CommissionRequest.Amount), "Amount must be positive, with at most two decimals.");
        }
    }
}

public interface IPublicHolidayService
{
    Task<IReadOnlyList<PublicHolidayDto>> ListAsync(Guid companyId, int year, int month, CancellationToken ct);
    Task<PublicHolidayDto> AddAsync(Guid companyId, PublicHolidayRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<IReadOnlyList<PublicHolidayDto>> SyncFromCalendarAsync(Guid companyId, int year, int month, CancellationToken ct);
}

public interface IHolidayPremiumService
{
    Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, HolidayPremiumRequest request, CancellationToken ct);
}

/// <summary>Company-scoped official holiday calendar. Holidays can be manually configured or synced from the Vali-Holiday calendar.</summary>
public sealed class PublicHolidayService(
    ICompanyAccessService access,
    ICompanyRepository companies,
    IPublicHolidayRepository holidays,
    IHolidayCalendarProvider calendarProvider,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IPublicHolidayService
{
    public async Task<IReadOnlyList<PublicHolidayDto>> ListAsync(Guid companyId, int year, int month, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        if (year is < 1900 or > 2200 || month is < 1 or > 12)
        {
            throw new RequestValidationException(nameof(month), "Provide a valid year and month.");
        }

        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        return [.. (await holidays.ListActiveAsync(companyId, company.CountryCode, from, to, ct)).Select(h => h.ToDto())];
    }

    public async Task<PublicHolidayDto> AddAsync(Guid companyId, PublicHolidayRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        if (request.Date.Year is < 1900 or > 2200)
        {
            throw new RequestValidationException(nameof(request.Date), "Provide a valid date.");
        }

        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        if (await holidays.FindActiveAsync(companyId, company.CountryCode, request.Date, ct) is not null)
        {
            throw new ConflictException("A holiday is already configured for this date.");
        }

        var holiday = new PublicHoliday
        {
            CompanyId = companyId,
            CountryCode = company.CountryCode,
            Date = request.Date,
            Name = request.Name.Trim(),
            SourceReference = request.SourceReference.Trim(),
            CreatedBy = access.RequireUserId(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        await holidays.AddAsync(holiday, ct);
        await audit.RecordAsync(companyId, "PublicHoliday.Created", nameof(PublicHoliday), holiday.Id, new { holiday.Date }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return holiday.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var holiday = await holidays.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PublicHoliday", id);
        holiday.Deactivate();
        await audit.RecordAsync(companyId, "PublicHoliday.Deactivated", nameof(PublicHoliday), id, new { holiday.Date }, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PublicHolidayDto>> SyncFromCalendarAsync(Guid companyId, int year, int month, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        if (month < 1 || month > 12 || year < 1900 || year > 2200)
        {
            throw new RequestValidationException(nameof(month), "Provide a valid year and month.");
        }

        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);

        // Fetch holidays from the external provider.
        var calendarHolidays = calendarProvider.GetHolidaysForMonth(year, month, company.CountryCode);
        if (calendarHolidays.Count == 0)
        {
            return [];
        }

        // Merge with existing holidays: skip if already present, add new ones.
        var synced = new List<PublicHolidayDto>();
        foreach (var calendarHoliday in calendarHolidays)
        {
            if (await holidays.FindActiveAsync(companyId, company.CountryCode, calendarHoliday.Date, ct) is not null)
            {
                // Already exists; skip.
                synced.Add((await holidays.FindActiveAsync(companyId, company.CountryCode, calendarHoliday.Date, ct))!.ToDto());
                continue;
            }

            // Create new holiday from calendar data.
            var holiday = new PublicHoliday
            {
                CompanyId = companyId,
                CountryCode = company.CountryCode,
                Date = calendarHoliday.Date,
                Name = calendarHoliday.Name,
                SourceReference = $"Vali-Holiday calendar ({calendarHoliday.Type})",
                CreatedBy = access.RequireUserId(),
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            };
            await holidays.AddAsync(holiday, ct);
            await audit.RecordAsync(companyId, "PublicHoliday.SyncedFromCalendar", nameof(PublicHoliday), holiday.Id, new { holiday.Date, calendarHoliday.Type }, ct);
            synced.Add(holiday.ToDto());
        }

        await unitOfWork.SaveChangesAsync(ct);
        return synced;
    }
}

/// <summary>
/// Colombia public-holiday premium: <c>BaseSalary / divisor x rate</c> (user-provided rule seeded as divisor 30, rate 0.90), read from the
/// effective-dated 'CO.HOLIDAY_PREMIUM' country rule. The holiday must be configured for the company; salary is read, never changed.
/// </summary>
public sealed class HolidayPremiumService(
    ICompanyAccessService access,
    ICompanyRepository companies,
    IPublicHolidayRepository holidays,
    IPayrollAdjustmentRepository adjustments,
    AdjustmentWorkflowSupport support,
    IOptions<HolidayPremiumOptions> premiumOptions,
    IOptions<ColombiaPayrollOptions> options,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IHolidayPremiumService
{
    private const string ColombiaCode = "CO";

    public async Task<PayrollAdjustmentDto> CreateAsync(Guid companyId, HolidayPremiumRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);

        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        if (!string.Equals(company.CountryCode, ColombiaCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestValidationException(nameof(request.HolidayDate), "The holiday premium is only available to Colombian companies.");
        }

        var holiday = await holidays.FindActiveAsync(companyId, ColombiaCode, request.HolidayDate, ct)
            ?? throw new RequestValidationException(nameof(request.HolidayDate), "The date is not a configured Colombian public holiday.");

        var (period, employee) = await support.LoadAsync(companyId, request.EmployeeId, request.PayrollPeriodId, ct);
        AdjustmentWorkflowSupport.RequireDateInPeriod(period, request.HolidayDate, nameof(request.HolidayDate), "holiday");

        if (!employee.IsPayableDuring(request.HolidayDate, request.HolidayDate))
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "The employee was not active on the holiday date.");
        }

        if (!string.Equals(employee.Currency, company.BaseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "The employee's salary currency differs from the company base currency; no conversion is applied.");
        }

        if (await adjustments.ExistsActiveForEventAsync(companyId, employee.Id, AdjustmentSources.HolidayPremium, request.HolidayDate, ct))
        {
            throw new ConflictException("A holiday premium already exists for this employee and holiday.");
        }

        var divisor = premiumOptions.Value.Divisor;
        var rate = premiumOptions.Value.Rate;
        if (divisor <= 0 || rate <= 0)
        {
            throw new MissingConfigurationException($"The '{HolidayPremiumOptions.SectionName}' configuration must define a positive Divisor and Rate.");
        }

        var amount = Math.Round(employee.BaseSalary / divisor * rate, options.Value.CurrencyDecimals, options.Value.Rounding);
        if (amount <= 0)
        {
            throw new RequestValidationException(nameof(request.EmployeeId), "The holiday premium is zero because the employee has no base salary.");
        }

        var item = await support.EnsureItemAsync(companyId, AdjustmentItemCodes.HolidayPremium, AdjustmentItemCodes.HolidayPremiumName, period, ct);
        var adjustment = new PayrollAdjustment
        {
            CompanyId = companyId,
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            ItemDefinitionId = item.Id,
            Amount = amount,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? $"{AdjustmentItemCodes.HolidayPremiumName}: {holiday.Name}" : request.Reason.Trim(),
            Source = AdjustmentSources.HolidayPremium,
            EventDate = request.HolidayDate,
            BasisAmount = employee.BaseSalary,
            Divisor = divisor,
            Rate = rate,
            CreatedBy = access.RequireUserId(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        await adjustments.AddAsync(adjustment, ct);
        await audit.RecordAsync(companyId, "PayrollAdjustment.HolidayPremiumCreated", nameof(PayrollAdjustment), adjustment.Id,
            new { adjustment.EmployeeId, adjustment.PayrollPeriodId, adjustment.EventDate }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment.ToDto();
    }
}
