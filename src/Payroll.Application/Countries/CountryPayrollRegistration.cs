using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Domain.Common;

namespace Payroll.Application.Countries;

public static class CountryPayrollRegistration
{
    /// <summary>Registers the resolver and the built-in countries. Adding a country is one more AddCountryCalculator call.</summary>
    public static IServiceCollection AddCountryPayroll(this IServiceCollection services)
    {
        services.TryAddScoped<IPayrollCalculatorResolver, PayrollCalculatorResolver>();
        services.TryAddScoped<ICompanyNetPayService, CompanyNetPayService>();
        services.TryAddScoped<IHolidayCalendarProvider, ValiHolidayProvider>();

        services.AddCountryCalculator<ColombiaPayrollCalculator, ColombiaPayrollOptions>();
        services.AddCountryCalculator<EcuadorPayrollCalculator, EcuadorPayrollOptions>();
        return services;
    }

    /// <summary>Registers one country's calculator and its currency/rounding options (override with <c>services.Configure&lt;TOptions&gt;</c>).</summary>
    public static IServiceCollection AddCountryCalculator<TCalculator, TOptions>(this IServiceCollection services)
        where TCalculator : class, IPayrollCalculator
        where TOptions : CountryPayrollOptions, new()
    {
        services.AddOptions<TOptions>();
        services.AddScoped<IPayrollCalculator, TCalculator>();
        return services;
    }
}

public interface ICompanyNetPayService
{
    Task<PayrollResult> CalculateAsync(Guid companyId, PayrollInput input, CancellationToken ct);
}

/// <summary>Example use: resolve the calculator from the company's country code and calculate net pay.</summary>
public sealed class CompanyNetPayService(
    ICompanyAccessService access,
    ICompanyRepository companies,
    IPayrollCalculatorResolver resolver) : ICompanyNetPayService
{
    public async Task<PayrollResult> CalculateAsync(Guid companyId, PayrollInput input, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var company = await companies.GetByIdAsync(companyId, ct) ?? throw new NotFoundException("Company", companyId);
        return await resolver.Resolve(company.CountryCode).CalculateAsync(input, ct);
    }
}
