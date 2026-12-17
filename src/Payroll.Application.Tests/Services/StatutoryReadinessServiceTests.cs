using Microsoft.Extensions.Options;
using Moq;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Countries;
using Payroll.Application.Options;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Common;
using Xunit;

namespace Payroll.Application.Tests.Services;

public sealed class StatutoryReadinessServiceTests
{
    [Fact]
    public async Task Development_fallback_accepts_historical_rules_items_and_classifications_only_when_opted_in()
    {
        var company = new Company
        {
            Id = Guid.NewGuid(),
            LegalName = "Acme",
            TaxId = "TAX"
        };
        var date = new DateOnly(2026, 12, 31);
        var oldDate = date.AddYears(-1);
        var earningId = Guid.NewGuid();
        var items = RequiredItems(company.Id, oldDate, earningId);
        var rules = new Mock<ICountryPayrollRulesProvider>();
        rules.Setup(x => x.FindRuleAsync("CO", It.IsAny<string>(), date, CountryPayrollRule.NationalJurisdiction, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CountryRule?)null);
        rules.Setup(x => x.FindLatestRuleAsync("CO", It.IsAny<string>(), CountryPayrollRule.NationalJurisdiction, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string code, string _, CancellationToken _) =>
                new CountryRule(Guid.NewGuid(), "CO", code, CountryPayrollRule.NationalJurisdiction, 1, oldDate, null, "test", new Dictionary<string, decimal>()));

        var definitions = new Mock<IPayrollItemDefinitionRepository>();
        definitions.Setup(x => x.ListEffectiveAsync(company.Id, date, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        definitions.Setup(x => x.ListAsync(company.Id, It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<PayrollItemDefinition>(items, 1, items.Count, items.Count));

        var statutory = new Mock<IStatutoryConfigurationRepository>();
        statutory.Setup(x => x.ListEffectiveClassificationsAsync(company.Id, "CO", date, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        statutory.Setup(x => x.ListClassificationsAsync(company.Id, "CO", null, It.IsAny<PageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<PayItemContributionBaseClassification>(
                Classifications(company.Id, earningId, oldDate), 1, 10, 2));

        var resolver = new Mock<IPayrollCalculatorResolver>();
        resolver.Setup(x => x.Resolve("CO")).Returns(new ColombiaPayrollCalculator(
            Microsoft.Extensions.Options.Options.Create(new ColombiaPayrollOptions()),
            rules.Object));

        var withoutFallback = new StatutoryReadinessService(
            resolver.Object, rules.Object, definitions.Object, statutory.Object,
            Microsoft.Extensions.Options.Options.Create(new StatutoryPayrollOptions()));
        var without = await withoutFallback.EvaluateAsync(company, date, CancellationToken.None);
        Assert.False(without.IsReady);

        var withFallback = new StatutoryReadinessService(
            resolver.Object, rules.Object, definitions.Object, statutory.Object,
            Microsoft.Extensions.Options.Options.Create(new StatutoryPayrollOptions { AllowDevelopmentFallbacks = true }));
        var with = await withFallback.EvaluateAsync(company, date, CancellationToken.None);
        Assert.True(with.IsReady);
    }

    private static IReadOnlyList<PayrollItemDefinition> RequiredItems(Guid companyId, DateOnly effectiveFrom, Guid earningId) =>
    [
        new() { Id = earningId, CompanyId = companyId, Code = "SALARY", Name = "Salary", Category = PayrollItemCategory.Earning, CalculationMethod = CalculationMethod.BaseSalary, EffectiveFrom = effectiveFrom },
        new() { Id = Guid.NewGuid(), CompanyId = companyId, Code = "HEALTH_EMPLOYEE", Name = "Health", Category = PayrollItemCategory.Deduction, CalculationMethod = CalculationMethod.CountryStatutory, EffectiveFrom = effectiveFrom },
        new() { Id = Guid.NewGuid(), CompanyId = companyId, Code = "PENSION_EMPLOYEE", Name = "Pension", Category = PayrollItemCategory.Deduction, CalculationMethod = CalculationMethod.CountryStatutory, EffectiveFrom = effectiveFrom },
        new() { Id = Guid.NewGuid(), CompanyId = companyId, Code = "HEALTH_EMPLOYER", Name = "Health employer", Category = PayrollItemCategory.EmployerContribution, Payer = PayerType.Employer, CalculationMethod = CalculationMethod.CountryStatutory, EffectiveFrom = effectiveFrom },
        new() { Id = Guid.NewGuid(), CompanyId = companyId, Code = "PENSION_EMPLOYER", Name = "Pension employer", Category = PayrollItemCategory.EmployerContribution, Payer = PayerType.Employer, CalculationMethod = CalculationMethod.CountryStatutory, EffectiveFrom = effectiveFrom }
    ];

    private static IReadOnlyList<PayItemContributionBaseClassification> Classifications(Guid companyId, Guid itemId, DateOnly effectiveFrom) =>
    [
        new() { Id = Guid.NewGuid(), CompanyId = companyId, ItemDefinitionId = itemId, CountryCode = "CO", BaseCategory = ColombiaBaseCategories.Health, IsIncluded = true, EffectiveFrom = effectiveFrom, SourceReference = "test" },
        new() { Id = Guid.NewGuid(), CompanyId = companyId, ItemDefinitionId = itemId, CountryCode = "CO", BaseCategory = ColombiaBaseCategories.Pension, IsIncluded = true, EffectiveFrom = effectiveFrom, SourceReference = "test" }
    ];
}
