using System.Globalization;
using System.Text;
using Payroll.Application.Abstractions;
using Payroll.Application.Calculation;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface IPayStubService
{
    Task<PayStubDto> GenerateAsync(Guid companyId, GeneratePayStubRequest request, CancellationToken ct);
    Task<PayStubDto> GetByIdAsync(Guid companyId, Guid payStubId, CancellationToken ct);
    Task<PagedResult<PayStubDto>> ListByEmployeeAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct);
    Task<PayStubDownload> DownloadAsync(Guid companyId, Guid payStubId, CancellationToken ct);
}

public sealed class PayStubService(
    ICompanyAccessService access,
    IPayStubRepository stubs,
    IPayrollRunRepository runs,
    IEmployeeRepository employees,
    IPayStubDocumentStore store,
    IAuditService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IPayStubService
{
    public async Task<PayStubDto> GenerateAsync(Guid companyId, GeneratePayStubRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var run = await runs.GetByIdAsync(companyId, request.PayrollRunId, ct) ?? throw new NotFoundException("PayrollRun", request.PayrollRunId);
        if (run.Status != PayrollRunStatus.Closed)
        {
            throw new ConflictException("Pay stubs can only be generated from closed payroll runs.");
        }

        var employee = await employees.GetByIdAsync(companyId, request.EmployeeId, ct) ?? throw new NotFoundException("Employee", request.EmployeeId);
        if (await stubs.ExistsAsync(companyId, run.Id, employee.Id, ct))
        {
            throw new ConflictException("A pay stub already exists for this employee and run.");
        }

        var lines = await stubs.GetLinesAsync(companyId, run.Id, employee.Id, ct);
        if (lines.Count == 0)
        {
            throw new ConflictException("The employee has no lines in this payroll run.");
        }

        var id = Guid.CreateVersion7();
        var reference = await store.SaveAsync(companyId, id, Render(run, employee, lines), ct);
        var stub = new PayStub
        {
            Id = id,
            CompanyId = companyId,
            PayrollRunId = run.Id,
            EmployeeId = employee.Id,
            DocumentReference = reference,
            GeneratedAtUtc = clock.GetUtcNow().UtcDateTime
        };

        await stubs.AddAsync(stub, ct);
        await audit.RecordAsync(companyId, "PayStub.Generated", nameof(PayStub), stub.Id, new { run.Id, employeeId = employee.Id }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return stub.ToDto();
    }

    public async Task<PagedResult<PayStubDto>> ListByEmployeeAsync(Guid companyId, Guid employeeId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(employees, companyId, employeeId, ct);
        return (await stubs.ListByEmployeeAsync(companyId, employeeId, page, ct)).Map(s => s.ToDto());
    }

    public async Task<PayStubDto> GetByIdAsync(Guid companyId, Guid payStubId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        var stub = await stubs.GetByIdAsync(companyId, payStubId, ct) ?? throw new NotFoundException("PayStub", payStubId);
        await access.RequireAsync(employees, companyId, stub.EmployeeId, ct);
        return stub.ToDto();
    }

    public async Task<PayStubDownload> DownloadAsync(Guid companyId, Guid payStubId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        var stub = await stubs.GetByIdAsync(companyId, payStubId, ct) ?? throw new NotFoundException("PayStub", payStubId);
        await access.RequireAsync(employees, companyId, stub.EmployeeId, ct);
        var content = await store.OpenReadAsync(companyId, stub.DocumentReference, ct);
        return new PayStubDownload(content, "text/plain; charset=utf-8", $"paystub-{stub.Id}.txt");
    }

    private static byte[] Render(PayrollRun run, Employee employee, IReadOnlyList<PayStubLineView> lines)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("PAY STUB");
        sb.AppendLine($"Employee number: {employee.EmployeeNumber}");
        sb.AppendLine($"Run: {run.RunNumber} ({run.Id})");
        sb.AppendLine();

        decimal earnings = 0, deductions = 0;
        foreach (var line in lines)
        {
            sb.AppendLine($"{line.Category,-22} {line.ItemCode,-20} {line.Amount.ToString("N2", inv),15} {line.Currency}");
            if (line.Category == PayrollItemCategory.Earning) earnings += line.Amount;
            if (line.Category == PayrollItemCategory.Deduction) deductions += line.Amount;
        }

        sb.AppendLine();
        sb.AppendLine($"Gross earnings: {earnings.ToString("N2", inv)}");
        sb.AppendLine($"Employee deductions: {deductions.ToString("N2", inv)}");
        sb.AppendLine($"Net pay: {(earnings - deductions).ToString("N2", inv)}");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }
}

public interface IPayrollReportService
{
    Task<CostSummaryDto> GetCostSummaryAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct);
    Task<RepresentativeReportDto> GetByRepresentativeAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct);
    Task<ReportExport> ExportCsvAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct);
}

public sealed class PayrollReportService(
    ICompanyAccessService access,
    IPayrollPeriodRepository periods,
    ICompanyRepository companies,
    IPayrollReportRepository reports) : IPayrollReportService
{
    private static readonly CompanyRole[] Readers = [.. CompanyRoles.Staff];

    public async Task<CostSummaryDto> GetCostSummaryAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct)
    {
        var (target, totals, _) = await LoadAsync(companyId, periodId, currency, ct);
        var sums = Sum(totals, target);
        return new CostSummaryDto(periodId, target, sums.Gross, sums.Deductions, sums.Employer, sums.Benefits, sums.Net, sums.Cost, Rates(totals, target));
    }

    public async Task<RepresentativeReportDto> GetByRepresentativeAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct)
    {
        var (target, totals, names) = await LoadAsync(companyId, periodId, currency, ct);
        var items = totals
            .GroupBy(t => t.RepresentativeId)
            .Select(g =>
            {
                var s = Sum(g, target);
                var name = g.Key is { } id && names.TryGetValue(id, out var n) ? n : null;
                return new RepresentativeTotalDto(g.Key, name, s.Gross, s.Deductions, s.Employer, s.Benefits, s.Net, s.Cost);
            })
            .ToList();
        return new RepresentativeReportDto(periodId, target, items, Rates(totals, target));
    }

    public async Task<ReportExport> ExportCsvAsync(Guid companyId, Guid periodId, string currency, CancellationToken ct)
    {
        var report = await GetByRepresentativeAsync(companyId, periodId, currency, ct);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("RepresentativeId,RepresentativeName,Currency,GrossEarnings,EmployeeDeductions,EmployerContributions,StatutoryBenefits,NetPay,TotalPayrollCost\n");
        foreach (var i in report.Items)
        {
            sb.Append(string.Join(',',
                i.RepresentativeId?.ToString() ?? "", Csv(i.RepresentativeName), report.Currency,
                i.GrossEarnings.ToString(inv), i.EmployeeDeductions.ToString(inv), i.EmployerContributions.ToString(inv),
                i.StatutoryBenefits.ToString(inv), i.NetPay.ToString(inv), i.TotalPayrollCost.ToString(inv))).Append('\n');
        }

        return new ReportExport(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"payroll-{periodId}-{report.Currency}.csv");
    }

    private async Task<(string Currency, IReadOnlyList<ReportLineTotal> Totals, IReadOnlyDictionary<Guid, string> Names)> LoadAsync(
        Guid companyId, Guid periodId, string currency, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Readers, ct);
        _ = await periods.GetByIdAsync(companyId, periodId, ct) ?? throw new NotFoundException("PayrollPeriod", periodId);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);

        var target = string.IsNullOrWhiteSpace(currency) ? company.BaseCurrency : currency.ToUpperInvariant();
        if (target != company.BaseCurrency && target != "USD")
        {
            throw new RequestValidationException(nameof(currency), $"Supported currencies are {company.BaseCurrency} and USD.");
        }

        var totals = await reports.GetLineTotalsAsync(companyId, periodId, ct);
        if (target == "USD" && target != company.BaseCurrency && totals.Any(t => t.UsdRate is null))
        {
            throw new ConflictException("A payroll run in this period has no stored exchange rate; USD conversion is unavailable.");
        }

        return (target, totals, await reports.GetRepresentativeNamesAsync(companyId, ct));
    }

    private static decimal Convert(ReportLineTotal t, string target) =>
        target == "USD" && t.UsdRate is { } rate ? Money.Round(t.Total * rate) : t.Total;

    private static (decimal Gross, decimal Deductions, decimal Employer, decimal Benefits, decimal Net, decimal Cost) Sum(
        IEnumerable<ReportLineTotal> totals, string target)
    {
        decimal Of(PayrollItemCategory c) => totals.Where(t => t.Category == c).Sum(t => Convert(t, target));
        var gross = Of(PayrollItemCategory.Earning);
        var deductions = Of(PayrollItemCategory.Deduction);
        var employer = Of(PayrollItemCategory.EmployerContribution);
        var benefits = Of(PayrollItemCategory.StatutoryBenefit);
        return (gross, deductions, employer, benefits, gross - deductions, gross + employer + benefits);
    }

    private static IReadOnlyList<AppliedRateDto> Rates(IEnumerable<ReportLineTotal> totals, string target) =>
        target != "USD"
            ? []
            : [.. totals
                .Where(t => t.UsdRate is not null && t.UsdRateDate is not null)
                .GroupBy(t => t.RunId)
                .Select(g => g.First())
                .Select(t => new AppliedRateDto(t.RunId, "COP", "USD", t.UsdRate!.Value, t.UsdRateDate!.Value))];

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        // Prefix formula-triggering characters to avoid spreadsheet injection.
        if ("=+-@".Contains(value[0])) value = "'" + value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
