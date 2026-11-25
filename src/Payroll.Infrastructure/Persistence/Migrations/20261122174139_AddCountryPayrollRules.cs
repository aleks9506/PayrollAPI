using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCountryPayrollRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "country_payroll_rules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    RuleCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Jurisdiction = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ParametersJson = table.Column<string>(type: "jsonb", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_country_payroll_rules", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "country_payroll_rules",
                columns: new[] { "Id", "CountryCode", "EffectiveFrom", "EffectiveTo", "IsActive", "Jurisdiction", "ParametersJson", "RuleCode", "SourceReference", "Version" },
                values: new object[,]
                {
                    { new Guid("0190a000-0000-7000-8000-000000000001"), "CO", new DateOnly(2024, 1, 1), null, true, "NATIONAL", "{\"rate\": 0.04}", "CO.HEALTH_EMPLOYEE", "SEED - unverified placeholder; confirm rate and effective date with a qualified payroll specialist before production use.", 1 },
                    { new Guid("0190a000-0000-7000-8000-000000000002"), "CO", new DateOnly(2024, 1, 1), null, true, "NATIONAL", "{\"rate\": 0.04}", "CO.PENSION_EMPLOYEE", "SEED - unverified placeholder; confirm rate and effective date with a qualified payroll specialist before production use.", 1 },
                    { new Guid("0190a000-0000-7000-8000-000000000003"), "EC", new DateOnly(2024, 1, 1), null, true, "NATIONAL", "{\"rate\": 0.0945}", "EC.IESS_EMPLOYEE", "SEED - unverified placeholder; confirm rate and effective date with a qualified payroll specialist before production use.", 1 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_country_payroll_rules_CountryCode_RuleCode_EffectiveFrom",
                table: "country_payroll_rules",
                columns: new[] { "CountryCode", "RuleCode", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_country_payroll_rules_CountryCode_RuleCode_Jurisdiction_Ver~",
                table: "country_payroll_rules",
                columns: new[] { "CountryCode", "RuleCode", "Jurisdiction", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "country_payroll_rules");
        }
    }
}
