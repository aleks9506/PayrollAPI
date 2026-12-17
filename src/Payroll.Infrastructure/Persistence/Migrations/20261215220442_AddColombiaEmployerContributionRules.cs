using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddColombiaEmployerContributionRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "country_payroll_rules",
                columns: new[] { "Id", "CountryCode", "EffectiveFrom", "EffectiveTo", "IsActive", "Jurisdiction", "ParametersJson", "RuleCode", "SourceReference", "Version" },
                values: new object[,]
                {
                    { new Guid("0190a000-0000-7000-8000-000000000004"), "CO", new DateOnly(2024, 1, 1), null, true, "NATIONAL", "{\"rate\": 0.085}", "CO.HEALTH_EMPLOYER", "User-provided Colombian employer contribution rate; verify against the authoritative rule before production use.", 1 },
                    { new Guid("0190a000-0000-7000-8000-000000000005"), "CO", new DateOnly(2024, 1, 1), null, true, "NATIONAL", "{\"rate\": 0.12}", "CO.PENSION_EMPLOYER", "User-provided Colombian employer contribution rate; verify against the authoritative rule before production use.", 1 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "country_payroll_rules",
                keyColumn: "Id",
                keyValue: new Guid("0190a000-0000-7000-8000-000000000004"));

            migrationBuilder.DeleteData(
                table: "country_payroll_rules",
                keyColumn: "Id",
                keyValue: new Guid("0190a000-0000-7000-8000-000000000005"));
        }
    }
}
