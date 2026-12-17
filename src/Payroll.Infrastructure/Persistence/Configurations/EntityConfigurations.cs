using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence.Configurations;

internal static class ConfigurationExtensions
{
    public static PropertyBuilder<decimal> Money(this PropertyBuilder<decimal> p) => p.HasPrecision(18, 2);
    public static PropertyBuilder<decimal?> Money(this PropertyBuilder<decimal?> p) => p.HasPrecision(18, 2);
}

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies");
        b.Property(x => x.LegalName).HasMaxLength(250);
        b.Property(x => x.TaxId).HasMaxLength(50);
        b.Property(x => x.CountryCode).HasMaxLength(2);
        b.Property(x => x.BaseCurrency).HasMaxLength(3);
        b.Property(x => x.TimeZone).HasMaxLength(100);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => x.TaxId).IsUnique();
    }
}

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> b)
    {
        b.ToTable("users");
        b.Property(x => x.Email).HasMaxLength(320);
        b.Property(x => x.DisplayName).HasMaxLength(200);
        b.Property(x => x.PasswordHash).HasMaxLength(500);
        b.Property(x => x.MustChangePassword).HasDefaultValue(false);
        b.HasIndex(x => x.Email).IsUnique();
    }
}

internal sealed class CompanyMembershipConfiguration : IEntityTypeConfiguration<CompanyMembership>
{
    public void Configure(EntityTypeBuilder<CompanyMembership> b)
    {
        b.ToTable("company_memberships");
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.UserId }).IsUnique();
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_tokens");
        b.Property(x => x.TokenHash).HasMaxLength(128);
        b.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
    }
}

internal sealed class WebSessionConfiguration : IEntityTypeConfiguration<WebSession>
{
    public void Configure(EntityTypeBuilder<WebSession> b)
    {
        b.ToTable("web_sessions", t => t.HasCheckConstraint("ck_web_sessions_lifetime_minutes", "\"LifetimeMinutes\" > 0"));
        b.Property(x => x.SessionHash).HasMaxLength(64);
        b.Property(x => x.Email).HasMaxLength(320);
        b.Property(x => x.DisplayName).HasMaxLength(200);
        b.Property(x => x.CompaniesJson).HasColumnType("jsonb");
        b.Property(x => x.ProtectedAccessToken).HasColumnType("text");
        b.Property(x => x.ProtectedRefreshToken).HasColumnType("text");
        b.Property(x => x.LifetimeMinutes).HasDefaultValue(WebSession.DefaultLifetimeMinutes);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.SessionHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.ExpiresAtUtc);
    }
}

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> b)
    {
        b.ToTable("teams");
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
    }
}

internal sealed class RepresentativeConfiguration : IEntityTypeConfiguration<Representative>
{
    public void Configure(EntityTypeBuilder<Representative> b)
    {
        b.ToTable("representatives");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Code).HasMaxLength(50);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.CompanyId);
    }
}

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.ToTable("departments");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.NameNormalized).HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.NameNormalized }).IsUnique();
    }
}

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("employees");
        b.Property(x => x.EmployeeNumber).HasMaxLength(50);
        b.Property(x => x.FirstName).HasMaxLength(100);
        b.Property(x => x.LastName).HasMaxLength(100);
        b.Property(x => x.Email).HasMaxLength(320);
        b.Property(x => x.JobTitle).HasMaxLength(200);
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.PaymentDetailsReference).HasMaxLength(200);
        b.Property(x => x.BaseSalary).Money();
        b.Property(x => x.WorkModality).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Representative>().WithMany().HasForeignKey(x => x.RepresentativeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.EmployeeNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.UserId });
    }
}

internal sealed class AllowanceConfigurationEntityConfiguration : IEntityTypeConfiguration<Payroll.Domain.Entities.AllowanceConfiguration>
{
    public void Configure(EntityTypeBuilder<Payroll.Domain.Entities.AllowanceConfiguration> b)
    {
        b.ToTable("allowance_configurations");
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
        b.Property(x => x.MonthlyAmount).Money();
        b.Property(x => x.MinimumWage).Money();
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.SourceReference).HasMaxLength(500);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.Type, x.EffectiveFrom }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Type, x.EffectiveFrom, x.EffectiveTo });
    }
}

internal sealed class PayScheduleConfiguration : IEntityTypeConfiguration<PaySchedule>
{
    public void Configure(EntityTypeBuilder<PaySchedule> b)
    {
        b.ToTable("pay_schedules");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.PayDayRule).HasMaxLength(500);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.CompanyId);
    }
}

internal sealed class EmployeePayScheduleConfiguration : IEntityTypeConfiguration<EmployeePaySchedule>
{
    public void Configure(EntityTypeBuilder<EmployeePaySchedule> b)
    {
        b.ToTable("employee_pay_schedules");
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PaySchedule>().WithMany().HasForeignKey(x => x.PayScheduleId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.EffectiveFrom }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.PayScheduleId });
    }
}

internal sealed class PayrollPeriodConfiguration : IEntityTypeConfiguration<PayrollPeriod>
{
    public void Configure(EntityTypeBuilder<PayrollPeriod> b)
    {
        b.ToTable("payroll_periods");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<PaySchedule>().WithMany().HasForeignKey(x => x.PayScheduleId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.PayScheduleId, x.StartDate, x.EndDate });
        b.ToTable(t => t.HasCheckConstraint("ck_payroll_periods_dates", "\"EndDate\" >= \"StartDate\""));
    }
}

internal sealed class PayrollItemDefinitionConfiguration : IEntityTypeConfiguration<PayrollItemDefinition>
{
    public void Configure(EntityTypeBuilder<PayrollItemDefinition> b)
    {
        b.ToTable("payroll_item_definitions");
        b.Property(x => x.Code).HasMaxLength(100);
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.Code, x.EffectiveFrom }).IsUnique();
    }
}

internal sealed class PayrollRuleConfiguration : IEntityTypeConfiguration<PayrollRule>
{
    public void Configure(EntityTypeBuilder<PayrollRule> b)
    {
        b.ToTable("payroll_rules");
        b.Property(x => x.CountryCode).HasMaxLength(2);
        b.Property(x => x.RuleType).HasMaxLength(100);
        b.Property(x => x.ParametersJson).HasColumnType("jsonb");
        b.Property(x => x.SourceReference).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.RuleType, x.Version }).IsUnique();
    }

    internal sealed class CompanyStatutoryConfigurationConfiguration : IEntityTypeConfiguration<CompanyStatutoryConfiguration>
    {
        public void Configure(EntityTypeBuilder<CompanyStatutoryConfiguration> b)
        {
            b.ToTable("company_statutory_configurations");
            b.Property(x => x.CountryCode).HasMaxLength(2);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.CountryCode }).IsUnique();
        }
    }

    internal sealed class PayItemContributionBaseClassificationConfiguration : IEntityTypeConfiguration<PayItemContributionBaseClassification>
    {
        public void Configure(EntityTypeBuilder<PayItemContributionBaseClassification> b)
        {
            b.ToTable("pay_item_contribution_base_classifications");
            b.Property(x => x.CountryCode).HasMaxLength(2);
            b.Property(x => x.BaseCategory).HasMaxLength(100);
            b.Property(x => x.SourceReference).HasMaxLength(500);
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PayrollItemDefinition>().WithMany().HasForeignKey(x => x.ItemDefinitionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.ItemDefinitionId, x.CountryCode, x.BaseCategory, x.EffectiveFrom });
        }
    }
}

internal sealed class PayrollAdjustmentConfiguration : IEntityTypeConfiguration<PayrollAdjustment>
{
    public void Configure(EntityTypeBuilder<PayrollAdjustment> b)
    {
        b.ToTable("payroll_adjustments");
        b.Property(x => x.Amount).Money();
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Source).HasMaxLength(50);
        b.Property(x => x.BasisAmount).HasPrecision(18, 2);
        b.Property(x => x.Divisor).HasPrecision(18, 4);
        b.Property(x => x.Rate).HasPrecision(18, 8);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PayrollPeriod>().WithMany().HasForeignKey(x => x.PayrollPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PayrollItemDefinition>().WithMany().HasForeignKey(x => x.ItemDefinitionId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.PayrollPeriodId });
        // One active holiday premium per employee and holiday, enforced by the database as well as the service.
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.EventDate })
            .IsUnique()
            .HasFilter("\"Source\" = 'HolidayPremium' AND NOT \"IsCancelled\"")
            .HasDatabaseName("ux_payroll_adjustments_active_holiday_premium");
    }
}

internal sealed class PublicHolidayConfiguration : IEntityTypeConfiguration<PublicHoliday>
{
    public void Configure(EntityTypeBuilder<PublicHoliday> b)
    {
        b.ToTable("public_holidays");
        b.Property(x => x.CountryCode).HasMaxLength(2);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.SourceReference).HasMaxLength(500);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.CountryCode, x.Date })
            .IsUnique()
            .HasFilter("\"IsActive\"")
            .HasDatabaseName("ux_public_holidays_active_date");
    }
}

internal sealed class PayrollRunConfiguration : IEntityTypeConfiguration<PayrollRun>
{
    public void Configure(EntityTypeBuilder<PayrollRun> b)
    {
        b.ToTable("payroll_runs");
        b.Property(x => x.CalculationSnapshotJson).HasColumnType("jsonb");
        b.Property(x => x.UsdExchangeRate).HasPrecision(18, 8);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<PayrollPeriod>().WithMany().HasForeignKey(x => x.PayrollPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => x.UsdExchangeRateId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.PayrollRunId).OnDelete(DeleteBehavior.ClientCascade);
        b.HasMany(x => x.Approvals).WithOne().HasForeignKey(a => a.PayrollRunId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Rules).WithOne().HasForeignKey(r => r.PayrollRunId).OnDelete(DeleteBehavior.ClientCascade);
        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation(x => x.Approvals).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation(x => x.Rules).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(x => x.IsActive);
        b.HasIndex(x => new { x.CompanyId, x.PayrollPeriodId, x.RunNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Status });
    }
}

internal sealed class PayrollLineConfiguration : IEntityTypeConfiguration<PayrollLine>
{
    public void Configure(EntityTypeBuilder<PayrollLine> b)
    {
        b.ToTable("payroll_lines");
        b.Property(x => x.Quantity).HasPrecision(18, 4);
        b.Property(x => x.Rate).HasPrecision(18, 8);
        b.Property(x => x.CalculationBasis).Money();
        b.Property(x => x.Amount).Money();
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.CalculationDetailsJson).HasColumnType("jsonb");
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PayrollItemDefinition>().WithMany().HasForeignKey(x => x.ItemDefinitionId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.PayrollRunId, x.EmployeeId });
    }
}

internal sealed class PayrollRunRuleConfiguration : IEntityTypeConfiguration<PayrollRunRule>
{
    public void Configure(EntityTypeBuilder<PayrollRunRule> b)
    {
        b.ToTable("payroll_run_rules");
        b.HasOne<PayrollRule>().WithMany().HasForeignKey(x => x.PayrollRuleId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PayrollRunId, x.PayrollRuleId });
    }
}

internal sealed class ApprovalConfiguration : IEntityTypeConfiguration<Approval>
{
    public void Configure(EntityTypeBuilder<Approval> b)
    {
        b.ToTable("approvals");
        b.Property(x => x.Comment).HasMaxLength(1000);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.PayrollRunId });
    }
}

internal sealed class VacationBalanceConfiguration : IEntityTypeConfiguration<VacationBalance>
{
    public void Configure(EntityTypeBuilder<VacationBalance> b)
    {
        b.ToTable("vacation_balances");
        b.Property(x => x.AccruedDays).HasPrecision(18, 4);
        b.Property(x => x.UsedDays).HasPrecision(18, 4);
        b.Ignore(x => x.AvailableDays);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId }).IsUnique();
    }
}

internal sealed class VacationTransactionConfiguration : IEntityTypeConfiguration<VacationTransaction>
{
    public void Configure(EntityTypeBuilder<VacationTransaction> b)
    {
        b.ToTable("vacation_transactions");
        b.Property(x => x.Days).HasPrecision(18, 4);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PayrollRun>().WithMany().HasForeignKey(x => x.PayrollRunId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Date });
    }
}

internal sealed class VacationEntitlementConfigurationConfiguration : IEntityTypeConfiguration<VacationEntitlementConfiguration>
{
    public void Configure(EntityTypeBuilder<VacationEntitlementConfiguration> b)
    {
        b.ToTable("vacation_entitlement_configurations");
        b.Property(x => x.CountryCode).HasMaxLength(2);
        b.Property(x => x.Unit).HasMaxLength(50);
        b.Property(x => x.EntitlementDays).HasPrecision(18, 4);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.CountryCode, x.EffectiveFrom });
        b.HasIndex(x => new { x.CompanyId, x.CountryCode, x.IsActive, x.EffectiveFrom });
    }
}

internal sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> b)
    {
        b.ToTable("exchange_rates");
        b.Property(x => x.FromCurrency).HasMaxLength(3);
        b.Property(x => x.ToCurrency).HasMaxLength(3);
        b.Property(x => x.Rate).HasPrecision(18, 8);
        b.Property(x => x.Source).HasMaxLength(200);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.FromCurrency, x.ToCurrency, x.RateDate });
        b.ToTable(t => t.HasCheckConstraint("ck_exchange_rates_rate", "\"Rate\" > 0"));
    }
}

internal sealed class PayStubConfiguration : IEntityTypeConfiguration<PayStub>
{
    public void Configure(EntityTypeBuilder<PayStub> b)
    {
        b.ToTable("pay_stubs");
        b.Property(x => x.DocumentReference).HasMaxLength(500);
        b.HasOne<PayrollRun>().WithMany().HasForeignKey(x => x.PayrollRunId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.PayrollRunId, x.EmployeeId }).IsUnique();
    }
}

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> b)
    {
        b.ToTable("audit_events");
        b.Property(x => x.Action).HasMaxLength(100);
        b.Property(x => x.EntityType).HasMaxLength(100);
        b.Property(x => x.MetadataJson).HasColumnType("jsonb");
        b.HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
    }

    internal sealed class BenefitItemConfiguration : IEntityTypeConfiguration<BenefitItem>
    {
        public void Configure(EntityTypeBuilder<BenefitItem> b)
        {
            b.ToTable("benefit_items");
            b.Property(x => x.Code).HasMaxLength(50);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PayrollItemDefinition>().WithMany().HasForeignKey(x => x.PayrollItemDefinitionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        }
    }

    internal sealed class BenefitConfigurationConfiguration : IEntityTypeConfiguration<BenefitConfiguration>
    {
        public void Configure(EntityTypeBuilder<BenefitConfiguration> b)
        {
            b.ToTable("benefit_configurations", t => t.HasCheckConstraint("ck_benefit_configuration_dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\""));
            b.Property(x => x.Rate).HasPrecision(18, 8);
            b.Property(x => x.FixedAmount).Money();
            b.Property(x => x.SourceReference).HasMaxLength(500);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<BenefitItem>().WithMany().HasForeignKey(x => x.BenefitItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.BenefitItemId, x.EffectiveFrom });
        }
    }

    internal sealed class EmployeeBenefitAssociationConfiguration : IEntityTypeConfiguration<EmployeeBenefitAssociation>
    {
        public void Configure(EntityTypeBuilder<EmployeeBenefitAssociation> b)
        {
            b.ToTable("employee_benefit_associations");
            b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BenefitItem>().WithMany().HasForeignKey(x => x.BenefitItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.BenefitItemId, x.EffectiveFrom }).IsUnique();
        }
    }

    internal sealed class ArlRiskClassConfiguration : IEntityTypeConfiguration<ArlRiskClass>
    {
        public void Configure(EntityTypeBuilder<ArlRiskClass> b)
        {
            b.ToTable("arl_risk_classes");
            b.Property(x => x.Code).HasMaxLength(50);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Rate).HasPrecision(18, 8);
            b.Property(x => x.SourceReference).HasMaxLength(500);
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BenefitItem>().WithMany().HasForeignKey(x => x.BenefitItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
            b.ToTable(t => t.HasCheckConstraint("ck_arl_risk_classes_rate", "\"Rate\" >= 0"));
        }
    }

    internal sealed class EmployeeArlRiskClassConfiguration : IEntityTypeConfiguration<EmployeeArlRiskClass>
    {
        public void Configure(EntityTypeBuilder<EmployeeArlRiskClass> b)
        {
            b.ToTable("employee_arl_risk_classes");
            b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ArlRiskClass>().WithMany().HasForeignKey(x => x.ArlRiskClassId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.EffectiveFrom }).IsUnique();
        }
    }
}
