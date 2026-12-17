using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;
using Payroll.Application.Countries;
using Payroll.Infrastructure.Configuration;
using Payroll.Infrastructure.Persistence;
using Payroll.Infrastructure.Persistence.Repositories;
using Payroll.Infrastructure.Security;
using Payroll.Infrastructure.Storage;

namespace Payroll.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        services.AddSingleton(PostgresConfiguration.Instance);

        services.AddScoped<ICompanyContext, CompanyContext>();
        services.AddDbContext<PayrollDbContext>((_, options) =>
            options.UseNpgsql(PostgresConfiguration.Instance.BuildConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history")));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        services.AddScoped<IRepresentativeRepository, RepresentativeRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IPayScheduleRepository, PayScheduleRepository>();
        services.AddScoped<IPayrollPeriodRepository, PayrollPeriodRepository>();
        services.AddScoped<IPayrollItemDefinitionRepository, PayrollItemDefinitionRepository>();
        services.AddScoped<IAllowanceConfigurationRepository, AllowanceConfigurationRepository>();
        services.AddScoped<IPayrollRuleRepository, PayrollRuleRepository>();
        services.AddScoped<ICountryPayrollRulesProvider, CountryPayrollRulesProvider>();
        services.AddScoped<IStatutoryConfigurationRepository, StatutoryConfigurationRepository>();
        services.AddScoped<IPayrollAdjustmentRepository, PayrollAdjustmentRepository>();
        services.AddScoped<IPublicHolidayRepository, PublicHolidayRepository>();
        services.AddScoped<IPayrollRunRepository, PayrollRunRepository>();
        services.AddScoped<IVacationRepository, VacationRepository>();
        services.AddScoped<IExchangeRateRepository, ExchangeRateRepository>();
        services.AddScoped<IPayStubRepository, PayStubRepository>();
        services.AddScoped<IPayrollReportRepository, PayrollReportRepository>();
        services.AddScoped<IAuditEventRepository, AuditEventRepository>();
        services.AddScoped<IBenefitsRepository, BenefitsRepository>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton(sp => new JwtKeyProvider(sp.GetRequiredService<IOptions<JwtOptions>>(), isDevelopment));
        services.AddSingleton<IAccessTokenService, JwtAccessTokenService>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();

        // Web sessions hold encrypted tokens; the Data Protection keys live in the database so every API instance can decrypt them.
        services.AddDataProtection()
            .SetApplicationName("Payroll.ApiService")
            .PersistKeysToDbContext<PayrollDbContext>();
        services.Configure<WebSessionOptions>(configuration.GetSection(WebSessionOptions.SectionName));
        services.AddScoped<IWebSessionStore, WebSessionStore>();
        services.AddHostedService<WebSessionPurgeService>();

        services.Configure<PayStubStorageOptions>(configuration.GetSection(PayStubStorageOptions.SectionName));
        services.AddSingleton<IPayStubDocumentStore, FilesystemPayStubDocumentStore>();
        return services;
    }
}
