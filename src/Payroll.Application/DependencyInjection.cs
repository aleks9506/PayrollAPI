using Microsoft.Extensions.DependencyInjection;
using Payroll.Application.Abstractions;
using Payroll.Application.Calculation;
using Payroll.Application.Services;

namespace Payroll.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IPayrollCalculationRule, BaseSalaryRule>();
        services.AddSingleton<IPayrollCalculationRule, AdjustmentRule>();
        services.AddSingleton<IPayrollCalculationRule, RulePercentageRule>();
        services.AddSingleton<IPayrollCalculator, PayrollCalculator>();
        services.AddSingleton<IBenefitAccrualCalculator, BenefitAccrualCalculator>();

        Countries.CountryPayrollRegistration.AddCountryPayroll(services);

        services.AddScoped<ICompanyAccessService, CompanyAccessService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<ICompanyMembershipService, CompanyMembershipService>();
        services.AddScoped<ITeamService, TeamService>();
        services.AddScoped<IRepresentativeService, RepresentativeService>();
        services.AddScoped<IPayScheduleService, PayScheduleService>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IPayrollPeriodService, PayrollPeriodService>();
        services.AddScoped<IPayrollItemDefinitionService, PayrollItemDefinitionService>();
        services.AddScoped<IPayrollRuleService, PayrollRuleService>();
        services.AddScoped<IPayrollAdjustmentService, PayrollAdjustmentService>();
        services.AddScoped<AdjustmentWorkflowSupport>();
        services.AddScoped<ICommissionService, CommissionService>();
        services.AddScoped<IPublicHolidayService, PublicHolidayService>();
        services.AddScoped<IHolidayPremiumService, HolidayPremiumService>();
        services.AddScoped<IPayrollRunService, PayrollRunService>();
        services.AddScoped<IStatutoryReadinessService, StatutoryReadinessService>();
        services.AddScoped<IStatutoryPayrollEngine, StatutoryPayrollEngine>();
        services.AddScoped<IStatutoryConfigurationService, StatutoryConfigurationService>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IVacationService, VacationService>();
        services.AddScoped<IVacationEntitlementConfigurationService, VacationEntitlementConfigurationService>();
        services.AddScoped<IExchangeRateService, ExchangeRateService>();
        services.AddScoped<IPayStubService, PayStubService>();
        services.AddScoped<IPayrollReportService, PayrollReportService>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        services.AddScoped<IBenefitsService, BenefitsService>();
        services.AddScoped<IAllowanceService, AllowanceService>();
        return services;
    }
}
