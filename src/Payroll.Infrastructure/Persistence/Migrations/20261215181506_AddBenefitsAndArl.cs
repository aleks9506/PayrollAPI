using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBenefitsAndArl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "benefit_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PayrollItemDefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_benefit_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_benefit_items_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_benefit_items_payroll_item_definitions_PayrollItemDefinitio~",
                        column: x => x.PayrollItemDefinitionId,
                        principalTable: "payroll_item_definitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "arl_risk_classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BenefitItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_arl_risk_classes", x => x.Id);
                    table.CheckConstraint("ck_arl_risk_classes_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_arl_risk_classes_benefit_items_BenefitItemId",
                        column: x => x.BenefitItemId,
                        principalTable: "benefit_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_arl_risk_classes_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "benefit_configurations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BenefitItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    CalculationMethod = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    CalculationBase = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    FixedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_benefit_configurations", x => x.Id);
                    table.CheckConstraint("ck_benefit_configuration_dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
                    table.ForeignKey(
                        name: "FK_benefit_configurations_benefit_items_BenefitItemId",
                        column: x => x.BenefitItemId,
                        principalTable: "benefit_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_benefit_configurations_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_benefit_associations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    BenefitItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_benefit_associations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_employee_benefit_associations_benefit_items_BenefitItemId",
                        column: x => x.BenefitItemId,
                        principalTable: "benefit_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_benefit_associations_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_benefit_associations_employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_arl_risk_classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArlRiskClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_arl_risk_classes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_employee_arl_risk_classes_arl_risk_classes_ArlRiskClassId",
                        column: x => x.ArlRiskClassId,
                        principalTable: "arl_risk_classes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_arl_risk_classes_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_arl_risk_classes_employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_arl_risk_classes_BenefitItemId",
                table: "arl_risk_classes",
                column: "BenefitItemId");

            migrationBuilder.CreateIndex(
                name: "IX_arl_risk_classes_CompanyId_Code",
                table: "arl_risk_classes",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_benefit_configurations_BenefitItemId",
                table: "benefit_configurations",
                column: "BenefitItemId");

            migrationBuilder.CreateIndex(
                name: "IX_benefit_configurations_CompanyId_BenefitItemId_EffectiveFrom",
                table: "benefit_configurations",
                columns: new[] { "CompanyId", "BenefitItemId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_benefit_items_CompanyId_Code",
                table: "benefit_items",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_benefit_items_PayrollItemDefinitionId",
                table: "benefit_items",
                column: "PayrollItemDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_employee_arl_risk_classes_ArlRiskClassId",
                table: "employee_arl_risk_classes",
                column: "ArlRiskClassId");

            migrationBuilder.CreateIndex(
                name: "IX_employee_arl_risk_classes_CompanyId_EmployeeId_EffectiveFrom",
                table: "employee_arl_risk_classes",
                columns: new[] { "CompanyId", "EmployeeId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_arl_risk_classes_EmployeeId",
                table: "employee_arl_risk_classes",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_employee_benefit_associations_BenefitItemId",
                table: "employee_benefit_associations",
                column: "BenefitItemId");

            migrationBuilder.CreateIndex(
                name: "IX_employee_benefit_associations_CompanyId_EmployeeId_BenefitI~",
                table: "employee_benefit_associations",
                columns: new[] { "CompanyId", "EmployeeId", "BenefitItemId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_benefit_associations_EmployeeId",
                table: "employee_benefit_associations",
                column: "EmployeeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "benefit_configurations");

            migrationBuilder.DropTable(
                name: "employee_arl_risk_classes");

            migrationBuilder.DropTable(
                name: "employee_benefit_associations");

            migrationBuilder.DropTable(
                name: "arl_risk_classes");

            migrationBuilder.DropTable(
                name: "benefit_items");
        }
    }
}
