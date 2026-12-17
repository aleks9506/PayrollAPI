using Moq;
using Payroll.Application.Countries;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;
using Xunit;

namespace Payroll.Application.Tests.Countries;

public sealed class ColombiaPayrollCalculatorTests
{
    [Fact]
    public async Task Calculates_employee_and_employer_health_and_pension_separately()
    {
        var rules = new Mock<ICountryPayrollRulesProvider>();
        rules.Setup(x => x.FindRuleAsync(
                "CO",
                It.IsAny<string>(),
                It.IsAny<DateOnly>(),
                CountryPayrollRule.NationalJurisdiction,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string country, string code, DateOnly date, string jurisdiction, CancellationToken _) =>
                new CountryRule(
                    Guid.NewGuid(),
                    country,
                    code,
                    jurisdiction,
                    1,
                    date,
                    null,
                    "user-provided Colombian contribution rates",
                    new Dictionary<string, decimal>
                    {
                        [CountryRule.RateParameter] = code switch
                        {
                            ColombiaRuleCodes.HealthEmployee => 0.04m,
                            ColombiaRuleCodes.PensionEmployee => 0.04m,
                            ColombiaRuleCodes.HealthEmployer => 0.085m,
                            ColombiaRuleCodes.PensionEmployer => 0.12m,
                            _ => throw new InvalidOperationException($"Unexpected rule code {code}.")
                        }
                    }));

        var calculator = new ColombiaPayrollCalculator(
            Microsoft.Extensions.Options.Options.Create(new ColombiaPayrollOptions()),
            rules.Object);

        var result = await calculator.CalculateAsync(
            new ColombiaPayrollInput(new DateOnly(2026, 12, 15), 1_000_000m, 0)
            {
                ContributionBases = new Dictionary<string, decimal>
                {
                    [ColombiaBaseCategories.Health] = 1_000_000m,
                    [ColombiaBaseCategories.Pension] = 1_000_000m
                }
            },
            CancellationToken.None);

        Assert.Equal(2, result.EmployeeDeductions.Count);
        Assert.Equal(2, result.EmployerContributions.Count);
        Assert.Equal(80_000m, result.TotalDeductions);
        Assert.Equal(920_000m, result.NetPay);
        Assert.Equal(205_000m, result.TotalEmployerCost);
        Assert.Equal(85_000m, result.EmployerContributions.Single(x => x.Code == ColombiaEmployerContributionCodes.Health).Amount);
        Assert.Equal(120_000m, result.EmployerContributions.Single(x => x.Code == ColombiaEmployerContributionCodes.Pension).Amount);
    }
}
