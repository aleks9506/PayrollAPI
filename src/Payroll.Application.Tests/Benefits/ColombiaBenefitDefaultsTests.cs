using Payroll.Application.Services;
using Xunit;

namespace Payroll.Application.Tests.Benefits;

public sealed class ColombiaBenefitDefaultsTests
{
    [Fact]
    public void Supplied_arl_rates_are_preserved_as_percentage_values()
    {
        Assert.Equal(
            new[] { 0.522m, 1.044m, 2.436m, 4.350m, 6.960m },
            ColombiaBenefitDefaults.ArlRiskClasses.Select(x => x.Rate));
    }

    [Fact]
    public void Defaults_include_ccf_and_severance_interest_rates_in_documentation()
    {
        Assert.Contains("vue.gov.co", ColombiaBenefitDefaults.Source);
        Assert.Contains("serviciodeempleo.gov.co", ColombiaBenefitDefaults.DecretoReference);
    }
}
