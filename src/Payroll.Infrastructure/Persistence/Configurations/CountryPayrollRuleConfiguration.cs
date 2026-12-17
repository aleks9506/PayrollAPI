using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payroll.Application.Countries;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence.Configurations;

internal sealed class CountryPayrollRuleConfiguration : IEntityTypeConfiguration<CountryPayrollRule>
{
    private const string SeedSource = "SEED - unverified placeholder; confirm rate and effective date with a qualified payroll specialist before production use.";
    private const string EmployerSeedSource = "User-provided Colombian employer contribution rate; verify against the authoritative rule before production use.";

    // Placeholder start date for seed data only; it is not a statement of when the statutory rate began.
    private static readonly DateOnly SeedEffectiveFrom = new(2024, 1, 1);

    public void Configure(EntityTypeBuilder<CountryPayrollRule> b)
    {
        b.ToTable("country_payroll_rules");
        b.Property(x => x.CountryCode).HasMaxLength(2);
        b.Property(x => x.RuleCode).HasMaxLength(100);
        b.Property(x => x.Jurisdiction).HasMaxLength(100);
        b.Property(x => x.ParametersJson).HasColumnType("jsonb");
        b.Property(x => x.SourceReference).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CountryCode, x.RuleCode, x.Jurisdiction, x.Version }).IsUnique();
        b.HasIndex(x => new { x.CountryCode, x.RuleCode, x.EffectiveFrom });

        // Seed data only. Colombia's pension solidarity rule is intentionally not seeded: its threshold and tiers are unconfirmed.
        b.HasData(
            Seed("0190a000-0000-7000-8000-000000000001", "CO", ColombiaRuleCodes.HealthEmployee, 0.04m),
            Seed("0190a000-0000-7000-8000-000000000002", "CO", ColombiaRuleCodes.PensionEmployee, 0.04m),
            Seed("0190a000-0000-7000-8000-000000000003", "EC", EcuadorRuleCodes.IessEmployee, 0.0945m),
            Seed("0190a000-0000-7000-8000-000000000004", "CO", ColombiaRuleCodes.HealthEmployer, 0.085m, EmployerSeedSource),
            Seed("0190a000-0000-7000-8000-000000000005", "CO", ColombiaRuleCodes.PensionEmployer, 0.12m, EmployerSeedSource));
    }

    private static CountryPayrollRule Seed(string id, string country, string ruleCode, decimal rate, string source = SeedSource) => new()
    {
        Id = Guid.Parse(id),
        CountryCode = country,
        RuleCode = ruleCode,
        ParametersJson = $"{{\"{CountryRule.RateParameter}\": {rate.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}",
        EffectiveFrom = SeedEffectiveFrom,
        SourceReference = source
    };
}
