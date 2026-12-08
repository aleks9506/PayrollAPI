using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCommissionsAndHolidayPremium : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BasisAmount",
                table: "payroll_adjustments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Divisor",
                table: "payroll_adjustments",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EventDate",
                table: "payroll_adjustments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Rate",
                table: "payroll_adjustments",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RuleVersion",
                table: "payroll_adjustments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "payroll_adjustments",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "public_holidays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_public_holidays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_public_holidays_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_payroll_adjustments_active_holiday_premium",
                table: "payroll_adjustments",
                columns: new[] { "CompanyId", "EmployeeId", "EventDate" },
                unique: true,
                filter: "\"Source\" = 'HolidayPremium' AND NOT \"IsCancelled\"");

            migrationBuilder.CreateIndex(
                name: "ux_public_holidays_active_date",
                table: "public_holidays",
                columns: new[] { "CompanyId", "CountryCode", "Date" },
                unique: true,
                filter: "\"IsActive\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "public_holidays");

            migrationBuilder.DropIndex(
                name: "ux_payroll_adjustments_active_holiday_premium",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "BasisAmount",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "Divisor",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "EventDate",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "Rate",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "RuleVersion",
                table: "payroll_adjustments");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "payroll_adjustments");
        }
    }
}
