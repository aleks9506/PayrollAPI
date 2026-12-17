using Moq;
using Payroll.Application.Abstractions;
using Payroll.Application.Contracts;
using Payroll.Application.Options;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Xunit;

namespace Payroll.Application.Tests.Reports;

public sealed class PayrollReportServiceTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid PeriodId = Guid.NewGuid();

    [Fact]
    public async Task Salary_report_uses_approved_lines_and_calculates_total()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                Detail("SALARY", "Monthly salary", CalculationMethod.BaseSalary, 1000m),
                Detail("CONNECTIVITY", "Connectivity allowance", CalculationMethod.FixedAmount, 100m)
            ]);
        var service = CreateService(reports);

        var result = await service.GetDetailedAsync(CompanyId, PeriodId, "salary", "COP", null, null, CancellationToken.None);

        Assert.Equal("Acme Ltd. — Salary", result.Title);
        Assert.Equal(3, result.Rows.Single().Values.Count);
        Assert.Equal(1100m, result.Rows.Single().Values[2]);
        Assert.Equal(1100m, result.Totals.Single().Values[2]);
    }

    [Fact]
    public async Task Statutory_benefits_report_marks_unconfigured_concepts_as_unavailable()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("SALARY", "Monthly salary", CalculationMethod.BaseSalary, 1000m)]);
        var result = await CreateService(reports).GetDetailedAsync(
            CompanyId, PeriodId, "statutory-benefits", "COP", null, null, CancellationToken.None);

        Assert.Null(result.Rows.Single().Values[0]);
        Assert.Null(result.Rows.Single().Values[3]);
        Assert.Equal(0m, result.Rows.Single().Values[4]);
    }

    [Fact]
    public async Task Statutory_benefits_report_does_not_count_severance_interest_as_severance_pay()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("SEVERANCE_INTEREST", "Severance interest", CalculationMethod.FixedAmount, 100m)]);

        var result = await CreateService(reports).GetDetailedAsync(
            CompanyId, PeriodId, "statutory-benefits", "COP", null, null, CancellationToken.None);

        Assert.Null(result.Rows.Single().Values[0]);
        Assert.Equal(100m, result.Rows.Single().Values[1]);
        Assert.Equal(100m, result.Rows.Single().Values[4]);
    }

    [Fact]
    public async Task Statutory_benefits_report_includes_family_compensation_fund()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("CCF", "Caja de Compensación Familiar", CalculationMethod.FixedAmount, 40m)]);

        var result = await CreateService(reports).GetDetailedAsync(
            CompanyId, PeriodId, "statutory-benefits", "COP", null, null, CancellationToken.None);

        Assert.Equal(40m, result.Rows.Single().Values[3]);
        Assert.Equal(40m, result.Rows.Single().Values[4]);
    }

    [Fact]
    public async Task Statutory_benefits_report_fills_service_bonus_column()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("CO.PRIMA_SERVICIOS", "Service Bonus", CalculationMethod.FixedAmount, 100000m)]);

        var result = await CreateService(reports).GetDetailedAsync(
            CompanyId, PeriodId, "statutory-benefits", "COP", null, null, CancellationToken.None);

        Assert.Equal("Service Bonus", result.Columns[3].Label);
        Assert.Equal(100000m, result.Rows.Single().Values[2]);
        Assert.Equal(100000m, result.Rows.Single().Values[4]);
    }

    [Fact]
    public async Task Export_includes_company_period_and_returns_xlsx()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("SALARY", "Monthly salary", CalculationMethod.BaseSalary, 1000m)]);
        var export = await CreateService(reports).ExportDetailedAsync(
            CompanyId, PeriodId, "salary", "COP", null, null, "xlsx", CancellationToken.None);

        Assert.EndsWith(".xlsx", export.FileName);
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(export.Content, 0, 2));
    }

    [Fact]
    public async Task Development_reporting_option_requests_unfinalized_lines()
    {
        var reports = new Mock<IPayrollReportRepository>();
        reports.Setup(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Detail("SALARY", "Monthly salary", CalculationMethod.BaseSalary, 1000m)]);

        var result = await CreateService(reports, allowUnfinalizedRuns: true).GetDetailedAsync(
            CompanyId, PeriodId, "salary", "COP", null, null, CancellationToken.None);

        Assert.Single(result.Rows);
        reports.Verify(r => r.GetLineDetailsAsync(CompanyId, PeriodId, null, null, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static PayrollReportService CreateService(
        Mock<IPayrollReportRepository> reports, bool allowUnfinalizedRuns = false)
    {
        var access = new Mock<ICompanyAccessService>();
        access.Setup(a => a.RequireAsync(CompanyId, It.IsAny<IReadOnlyCollection<CompanyRole>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyMembership { CompanyId = CompanyId, Role = CompanyRole.Payroll });
        var periods = new Mock<IPayrollPeriodRepository>();
        periods.Setup(p => p.GetByIdAsync(CompanyId, PeriodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PayrollPeriod.Create(CompanyId, Guid.NewGuid(), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 5)));
        var companies = new Mock<ICompanyRepository>();
        companies.Setup(c => c.GetByIdAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Company { LegalName = "Acme Ltd.", TaxId = "TAX", CreatedAtUtc = DateTime.UtcNow });
        return new PayrollReportService(
            access.Object,
            periods.Object,
            companies.Object,
            reports.Object,
            Microsoft.Extensions.Options.Options.Create(new ReportingOptions
            {
                AllowUnfinalizedRuns = allowUnfinalizedRuns
            }));
    }

    private static readonly Guid EmployeeId = Guid.NewGuid();

    private static ReportLineDetail Detail(string code, string name, CalculationMethod method, decimal amount) =>
        new(EmployeeId, "EMP-1", "Employee One", "Analyst", null, null, null, null,
            code, name, PayrollItemCategory.Earning, method, amount, "COP", 4000m, new DateOnly(2026, 12, 31));
}
