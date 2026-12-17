using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Common;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence;

public sealed class PayrollDbContext(DbContextOptions<PayrollDbContext> options, ICompanyContext companyContext)
    : DbContext(options), Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.IDataProtectionKeyContext
{
    public DbSet<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey> DataProtectionKeys => Set<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey>();
    public DbSet<WebSession> WebSessions => Set<WebSession>();

    // Read by the query filters at query time; null (no authorized company) matches nothing.
    private Guid? CurrentCompanyId => companyContext.CompanyId;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<CompanyMembership> Memberships => Set<CompanyMembership>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Representative> Representatives => Set<Representative>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AllowanceConfiguration> AllowanceConfigurations => Set<AllowanceConfiguration>();
    public DbSet<PaySchedule> PaySchedules => Set<PaySchedule>();
    public DbSet<EmployeePaySchedule> EmployeePaySchedules => Set<EmployeePaySchedule>();
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
    public DbSet<PayrollItemDefinition> PayrollItemDefinitions => Set<PayrollItemDefinition>();
    public DbSet<PayrollRule> PayrollRules => Set<PayrollRule>();
    public DbSet<CountryPayrollRule> CountryPayrollRules => Set<CountryPayrollRule>();
    public DbSet<CompanyStatutoryConfiguration> CompanyStatutoryConfigurations => Set<CompanyStatutoryConfiguration>();
    public DbSet<PayItemContributionBaseClassification> PayItemContributionBaseClassifications => Set<PayItemContributionBaseClassification>();
    public DbSet<PayrollAdjustment> PayrollAdjustments => Set<PayrollAdjustment>();
    public DbSet<PublicHoliday> PublicHolidays => Set<PublicHoliday>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<PayrollRunRule> PayrollRunRules => Set<PayrollRunRule>();
    public DbSet<Approval> Approvals => Set<Approval>();
    public DbSet<VacationBalance> VacationBalances => Set<VacationBalance>();
    public DbSet<VacationTransaction> VacationTransactions => Set<VacationTransaction>();
    public DbSet<VacationEntitlementConfiguration> VacationEntitlementConfigurations => Set<VacationEntitlementConfiguration>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<PayStub> PayStubs => Set<PayStub>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<BenefitItem> BenefitItems => Set<BenefitItem>();
    public DbSet<BenefitConfiguration> BenefitConfigurations => Set<BenefitConfiguration>();
    public DbSet<EmployeeBenefitAssociation> EmployeeBenefitAssociations => Set<EmployeeBenefitAssociation>();
    public DbSet<ArlRiskClass> ArlRiskClasses => Set<ArlRiskClass>();
    public DbSet<EmployeeArlRiskClass> EmployeeArlRiskClasses => Set<EmployeeArlRiskClass>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayrollDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            // Keys are assigned client-side (Guid v7); marking them as never generated makes EF treat new graph members as Added.
            if (typeof(Entity).IsAssignableFrom(entityType.ClrType))
            {
                entityType.FindProperty(nameof(Entity.Id))!.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
            }

            foreach (var property in entityType.GetProperties())
            {
                var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (type.IsEnum)
                {
                    property.SetProviderClrType(typeof(string));
                    property.SetMaxLength(50);
                }
            }

            // Defense in depth: memberships are looked up by user before a company is known, so they are not filtered.
            if (typeof(CompanyEntity).IsAssignableFrom(entityType.ClrType) && entityType.ClrType != typeof(CompanyMembership))
            {
                var parameter = Expression.Parameter(entityType.ClrType, "e");
                var companyId = Expression.Convert(Expression.Property(parameter, nameof(CompanyEntity.CompanyId)), typeof(Guid?));
                var current = Expression.Property(Expression.Constant(this), nameof(CurrentCompanyId));
                entityType.SetQueryFilter(Expression.Lambda(Expression.Equal(companyId, current), parameter));
            }
        }
    }
}
