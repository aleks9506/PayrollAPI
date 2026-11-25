using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStatutoryPayrollConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_statutory_configurations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EnabledByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    EnabledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DisabledByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DisabledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_statutory_configurations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_statutory_configurations_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pay_item_contribution_base_classifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemDefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    BaseCategory = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsIncluded = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pay_item_contribution_base_classifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pay_item_contribution_base_classifications_companies_Compan~",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pay_item_contribution_base_classifications_payroll_item_def~",
                        column: x => x.ItemDefinitionId,
                        principalTable: "payroll_item_definitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_statutory_configurations_CompanyId_CountryCode",
                table: "company_statutory_configurations",
                columns: new[] { "CompanyId", "CountryCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pay_item_contribution_base_classifications_CompanyId_ItemDe~",
                table: "pay_item_contribution_base_classifications",
                columns: new[] { "CompanyId", "ItemDefinitionId", "CountryCode", "BaseCategory", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_pay_item_contribution_base_classifications_ItemDefinitionId",
                table: "pay_item_contribution_base_classifications",
                column: "ItemDefinitionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_statutory_configurations");

            migrationBuilder.DropTable(
                name: "pay_item_contribution_base_classifications");
        }
    }
}
