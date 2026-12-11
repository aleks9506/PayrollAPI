using System.Globalization;
using System.Text;
using ClosedXML.Excel;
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
    Task<PayrollReportDto> GetDetailedAsync(
        Guid companyId, Guid periodId, string reportType, string currency, Guid? employeeId, Guid? teamId, CancellationToken ct);
    Task<ReportExport> ExportDetailedAsync(
        Guid companyId, Guid periodId, string reportType, string currency, Guid? employeeId, Guid? teamId, string format, CancellationToken ct);
}

public sealed class PayrollReportService(
    ICompanyAccessService access,
    IPayrollPeriodRepository periods,
    ICompanyRepository companies,
    IPayrollReportRepository reports) : IPayrollReportService
{
    private static readonly CompanyRole[] Readers = [.. CompanyRoles.Staff];
    private static readonly string[] DetailedTypes =
        ["colombia-team", "salary", "social-security", "team-payroll", "statutory-benefits", "total-by-representative"];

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

    public async Task<PayrollReportDto> GetDetailedAsync(
        Guid companyId, Guid periodId, string reportType, string currency, Guid? employeeId, Guid? teamId, CancellationToken ct)
    {
        var (company, period, target, details) = await LoadDetailsAsync(
            companyId, periodId, reportType, currency, employeeId, teamId, ct);
        var title = Title(company.LegalName, reportType);
        var rate = details.Select(x => x.UsdRate).FirstOrDefault(x => x is not null);
        var rateDate = details.Select(x => x.UsdRateDate).FirstOrDefault(x => x is not null);
        if (target == "USD" && rate is null)
        {
            throw new ConflictException("The selected payroll run has no stored exchange rate; USD conversion is unavailable.");
        }

        return BuildReport(reportType, title, company.LegalName, period, target, rate, rateDate, details);
    }

    public async Task<ReportExport> ExportDetailedAsync(
        Guid companyId, Guid periodId, string reportType, string currency, Guid? employeeId, Guid? teamId, string format, CancellationToken ct)
    {
        var report = await GetDetailedAsync(companyId, periodId, reportType, currency, employeeId, teamId, ct);
        var safeTitle = Sanitize($"{report.CompanyName}_{ReportName(reportType)}_{report.PeriodEnd:yyyy-MM}");
        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            return new ReportExport(ToCsv(report), "text/csv; charset=utf-8", $"{safeTitle}.csv");
        }

        if (string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return new ReportExport(ToExcel(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{safeTitle}.xlsx");
        }

        throw new RequestValidationException(nameof(format), "Supported report formats are csv and xlsx.");
    }

    private async Task<(Company Company, PayrollPeriod Period, string Currency, IReadOnlyList<ReportLineDetail> Details)> LoadDetailsAsync(
        Guid companyId, Guid periodId, string reportType, string currency, Guid? employeeId, Guid? teamId, CancellationToken ct)
    {
        await access.RequireAsync(companyId, Readers, ct);
        if (!DetailedTypes.Contains(reportType, StringComparer.OrdinalIgnoreCase))
        {
            throw new RequestValidationException(nameof(reportType), "The requested report is not supported.");
        }

        var period = await periods.GetByIdAsync(companyId, periodId, ct) ?? throw new NotFoundException("PayrollPeriod", periodId);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        var target = string.IsNullOrWhiteSpace(currency) ? company.BaseCurrency : currency.ToUpperInvariant();
        if (target != company.BaseCurrency && target != "USD")
        {
            throw new RequestValidationException(nameof(currency), $"Supported currencies are {company.BaseCurrency} and USD.");
        }

        return (company, period, target, await reports.GetLineDetailsAsync(companyId, periodId, employeeId, teamId, ct));
    }

    private static PayrollReportDto BuildReport(
        string reportType, string title, string companyName, PayrollPeriod period, string currency,
        decimal? rate, DateOnly? rateDate, IReadOnlyList<ReportLineDetail> details)
    {
        IReadOnlyList<PayrollReportColumnDto> columns = reportType.ToLowerInvariant() switch
        {
            "colombia-team" => [new("position", "Position", false), new("employee", "Employee Name", false), new("amount", "Amount", true), new("commission", "Commission", true)],
            "salary" => [new("employee", "Employee Name", false), new("monthly", "Monthly Payment", true), new("connectivity", "Connectivity Allowance", true), new("total", "Total", true)],
            "social-security" => [new("employee", "Employee Name", false), new("health", "Healthcare", true), new("arl", "Workplace Risk Coverage (ARL)", true), new("pension", "Pension", true), new("family", "Family Compensation Fund", true), new("total", "Total", true)],
            "team-payroll" => [new("summary", "Summary", false), new("cop", "COP", true), new("usd", "USD", true)],
            "statutory-benefits" => [new("employee", "Employee Name", false), new("severance", "Severance Pay", true), new("interest", "Severance Interest", true), new("bonus", "Service Bonus", true), new("vacation", "Vacation", true), new("equipment", "Work-related Equipment", true), new("total", "Total", true)],
            _ => [new("representative", "Representative", false), new("cop", "COP", true), new("usd", "USD", true)]
        };

        var rows = new List<PayrollReportRowDto>();
        switch (reportType.ToLowerInvariant())
        {
            case "colombia-team":
                foreach (var group in details.GroupBy(x => x.EmployeeId).OrderBy(x => x.First().EmployeeName))
                {
                    var first = group.First();
                    rows.Add(new(["" + first.Position, first.EmployeeName],
                        [Sum(group, x => x.Category == PayrollItemCategory.Earning && !IsCommission(x), currency, false),
                         Sum(group, IsCommission, currency, false)]));
                }
                break;
            case "salary":
                foreach (var group in details.GroupBy(x => x.EmployeeId).OrderBy(x => x.First().EmployeeName))
                {
                    var first = group.First();
                    var monthly = Sum(group, x => x.CalculationMethod == CalculationMethod.BaseSalary, currency, false);
                    var connectivity = Sum(group, IsConnectivity, currency, false);
                    rows.Add(new([first.EmployeeName], [monthly, connectivity, monthly + connectivity]));
                }
                break;
            case "social-security":
                foreach (var group in details.GroupBy(x => x.EmployeeId).OrderBy(x => x.First().EmployeeName))
                {
                    var first = group.First();
                    var health = Sum(group, IsHealth, currency, false);
                    var arl = Sum(group, IsArl, currency, false);
                    var pension = Sum(group, IsPension, currency, false);
                    var family = Sum(group, IsFamily, currency, false);
                    rows.Add(new([first.EmployeeName], [health, arl, pension, family, health + arl + pension + family]));
                }
                break;
            case "team-payroll":
                AddSummary(rows, "Salary", details, x => x.CalculationMethod == CalculationMethod.BaseSalary, rate);
                AddSummary(rows, "Social Security", details, IsSocial, rate);
                AddSummary(rows, "Employee Benefits", details, IsBenefit, rate);
                break;
            case "statutory-benefits":
                foreach (var group in details.GroupBy(x => x.EmployeeId).OrderBy(x => x.First().EmployeeName))
                {
                    var first = group.First();
                    var values = new[]
                    {
                        SumNullable(group, IsSeverance, currency),
                        SumNullable(group, IsSeveranceInterest, currency),
                        SumNullable(group, IsServiceBonus, currency),
                        SumNullable(group, IsVacation, currency),
                        SumNullable(group, IsEquipment, currency)
                    };
                    rows.Add(new([first.EmployeeName], [.. values, values.Where(x => x is not null).Sum(x => x ?? 0m)]));
                }
                break;
            case "total-by-representative":
                foreach (var group in details.GroupBy(x => x.RepresentativeName ?? "Unassigned").OrderBy(x => x.Key))
                {
                    var cop = group.Sum(x => x.Amount);
                    rows.Add(new([group.Key], [Money.Round(cop), rate is null ? null : Money.Round(cop * rate.Value)]));
                }
                break;
        }

        IReadOnlyList<PayrollReportTotalDto> totals = rows.Count == 0
            ? Array.Empty<PayrollReportTotalDto>()
            : [new PayrollReportTotalDto("Total", [.. Enumerable.Range(0, rows[0].Values.Count)
                .Select(i => rows.Sum(r => r.Values.ElementAtOrDefault(i) ?? 0m))])];
        return new PayrollReportDto(reportType, title, companyName, period.Id, period.StartDate, period.EndDate,
            currency, rate, rateDate, columns, rows, totals);
    }

    private static void AddSummary(List<PayrollReportRowDto> rows, string label, IEnumerable<ReportLineDetail> details,
        Func<ReportLineDetail, bool> predicate, decimal? rate)
    {
        var cop = Sum(details, predicate, "COP", false);
        rows.Add(new([label], [cop, rate is null ? null : Money.Round(cop * rate.Value)]));
    }

    private static decimal Sum(IEnumerable<ReportLineDetail> details, Func<ReportLineDetail, bool> predicate, string currency, bool nullable) =>
        Money.Round(details.Where(predicate).Sum(x => Converted(x, currency)));

    private static decimal? SumNullable(IEnumerable<ReportLineDetail> details, Func<ReportLineDetail, bool> predicate, string currency)
    {
        var matching = details.Where(predicate).ToList();
        return matching.Count == 0 ? null : Sum(matching, _ => true, currency, false);
    }

    private static decimal Converted(ReportLineDetail line, string currency) =>
        currency == "USD" && line.UsdRate is { } rate ? line.Amount * rate : line.Amount;

    private static bool IsCommission(ReportLineDetail x) => x.ItemCode.Equals("COMMISSION", StringComparison.OrdinalIgnoreCase);
    private static bool IsConnectivity(ReportLineDetail x) => Has(x, "CONNECTIVITY", "CONECTIVIDAD");
    private static bool IsHealth(ReportLineDetail x) => Has(x, "HEALTH", "SALUD");
    private static bool IsArl(ReportLineDetail x) => Has(x, "ARL", "RISK", "RIESGO");
    private static bool IsPension(ReportLineDetail x) => Has(x, "PENSION", "PENSIÓN");
    private static bool IsFamily(ReportLineDetail x) => Has(x, "FAMILY", "FAMILIAR", "COMPENSATION", "COMPENSACION", "CAJA");
    private static bool IsSocial(ReportLineDetail x) => IsHealth(x) || IsArl(x) || IsPension(x) || IsFamily(x);
    private static bool IsSeverance(ReportLineDetail x) => Has(x, "SEVERANCE", "CESANT");
    private static bool IsSeveranceInterest(ReportLineDetail x) => Has(x, "SEVERANCE_INTEREST", "INTEREST", "INTERESES");
    private static bool IsServiceBonus(ReportLineDetail x) => Has(x, "SERVICE_BONUS", "BONUS", "PRIMA");
    private static bool IsVacation(ReportLineDetail x) => Has(x, "VACATION", "VACACIONES");
    private static bool IsEquipment(ReportLineDetail x) => Has(x, "EQUIPMENT", "DOTACION");
    private static bool IsBenefit(ReportLineDetail x) => IsSeverance(x) || IsSeveranceInterest(x) || IsServiceBonus(x) || IsVacation(x) || IsEquipment(x);
    private static bool Has(ReportLineDetail x, params string[] terms) =>
        terms.Any(term => x.ItemCode.Contains(term, StringComparison.OrdinalIgnoreCase)
            || x.ItemName.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string ReportName(string type) => type switch
    {
        "colombia-team" => "Colombia Team",
        "salary" => "Salary",
        "social-security" => "Social Security",
        "team-payroll" => "Team's Payroll",
        "statutory-benefits" => "Statutory Employee Benefits",
        _ => "Total by Representative"
    };

    private static string Title(string companyName, string type) => $"{companyName} — {ReportName(type)}";

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(c => invalid.Contains(c) || c is '—' or '/' or '\\' ? '_' : c));
    }

    private static byte[] ToCsv(PayrollReportDto report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Csv(report.Title));
        sb.AppendLine(Csv($"Company: {report.CompanyName}"));
        sb.AppendLine(Csv($"Period: {report.PeriodStart:yyyy-MM-dd} to {report.PeriodEnd:yyyy-MM-dd}"));
        if (report.Trm is { } rate) sb.AppendLine(Csv($"TRM: {rate.ToString(CultureInfo.InvariantCulture)} ({report.ConversionDate:yyyy-MM-dd})"));
        sb.AppendLine(string.Join(',', report.Columns.Select(c => Csv(c.Label))));
        foreach (var row in report.Rows)
        {
            sb.AppendLine(string.Join(',', row.Labels.Concat(row.Values.Select(v => v?.ToString(CultureInfo.InvariantCulture) ?? ""))));
        }
        foreach (var total in report.Totals)
        {
            sb.AppendLine(string.Join(',', new[] { Csv(total.Label) }.Concat(total.Values.Select(v => v?.ToString(CultureInfo.InvariantCulture) ?? ""))));
        }
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static byte[] ToExcel(PayrollReportDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Report");
        sheet.Cell(1, 1).Value = report.Title;
        sheet.Cell(2, 1).Value = $"Company: {report.CompanyName}";
        sheet.Cell(3, 1).Value = $"Period: {report.PeriodStart:yyyy-MM-dd} to {report.PeriodEnd:yyyy-MM-dd}";
        if (report.Trm is { } rate)
        {
            sheet.Cell(4, 1).Value = "TRM";
            sheet.Cell(4, 2).Value = rate;
            sheet.Cell(4, 3).Value = report.ConversionDate?.ToString("yyyy-MM-dd");
        }
        var headerRow = report.Trm is null ? 5 : 6;
        for (var i = 0; i < report.Columns.Count; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = report.Columns[i].Label;
        }
        for (var r = 0; r < report.Rows.Count; r++)
        {
            var row = report.Rows[r];
            for (var c = 0; c < row.Labels.Count; c++) sheet.Cell(headerRow + 1 + r, c + 1).Value = row.Labels[c];
            for (var c = 0; c < row.Values.Count; c++)
            {
                if (row.Values[c] is { } value) sheet.Cell(headerRow + 1 + r, row.Labels.Count + c + 1).Value = value;
            }
        }
        var totalRow = headerRow + 1 + report.Rows.Count;
        foreach (var total in report.Totals)
        {
            sheet.Cell(totalRow, 1).Value = total.Label;
            for (var c = 0; c < total.Values.Count; c++)
            {
                if (total.Values[c] is { } value) sheet.Cell(totalRow, c + 1).Value = value;
            }
        }
        sheet.Row(headerRow).Style.Font.Bold = true;
        sheet.Row(headerRow).Style.Fill.BackgroundColor = XLColor.LightBlue;
        sheet.Row(totalRow).Style.Font.Bold = true;
        sheet.Row(totalRow).Style.Fill.BackgroundColor = XLColor.LightBlue;
        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@".Contains(value[0])) value = "'" + value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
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

}
