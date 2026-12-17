using Payroll.Application.Contracts;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Xunit;

namespace Payroll.Application.Tests.Benefits;

public sealed class AllowanceEligibilityCalculatorTests
{
    private static AllowanceConfiguration Configuration(AllowanceType type = AllowanceType.Transportation) => new()
    {
        CompanyId = Guid.NewGuid(), Type = type, MonthlyAmount = 249095m,
        MinimumWage = 1750905m, Currency = "COP", EffectiveFrom = new DateOnly(2026, 1, 1)
    };

    private static Employee Employee(decimal salary, WorkModality modality) => new()
    {
        CompanyId = Guid.NewGuid(), EmployeeNumber = "E1", FirstName = "A", LastName = "B",
        JobTitle = "Worker", HireDate = new DateOnly(2026, 1, 1), BaseSalary = salary,
        Currency = "COP", WorkModality = modality
    };

    [Fact]
    public void Transportation_includes_salary_at_two_minimum_wages()
    {
        var result = AllowanceEligibilityCalculator.Evaluate(Employee(3501810m, WorkModality.OnSite),
            Configuration(), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        Assert.True(result.Eligible);
        Assert.Equal(249095m, result.Amount);
    }

    [Fact]
    public void Connectivity_requires_salary_below_two_minimum_wages()
    {
        var result = AllowanceEligibilityCalculator.Evaluate(Employee(3501810m, WorkModality.Telework),
            Configuration(AllowanceType.DigitalConnectivity), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        Assert.False(result.Eligible);
    }

    [Fact]
    public void Partial_month_is_prorated_and_modalities_are_mutually_exclusive()
    {
        var result = AllowanceEligibilityCalculator.Evaluate(Employee(2000000m, WorkModality.WorkFromHome),
            Configuration(AllowanceType.DigitalConnectivity), new DateOnly(2026, 1, 16), new DateOnly(2026, 1, 31));
        Assert.True(result.Eligible);
        Assert.Equal(128565.16m, result.Amount);
        Assert.Equal(AllowanceType.DigitalConnectivity, result.AllowanceType);
    }
}
