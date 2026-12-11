using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "departments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NameNormalized = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_departments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_departments_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                INSERT INTO departments ("Id", "Name", "NameNormalized", "IsActive", "CompanyId")
                SELECT
                    (substr(hash, 1, 8) || '-' || substr(hash, 9, 4) || '-' || substr(hash, 13, 4) || '-' ||
                     substr(hash, 17, 4) || '-' || substr(hash, 21, 12))::uuid,
                    MIN(trimmed_name),
                    normalized_name,
                    TRUE,
                    "CompanyId"
                FROM (
                    SELECT
                        "CompanyId",
                        trim("Department") AS trimmed_name,
                        upper(trim("Department")) AS normalized_name,
                        md5("CompanyId"::text || ':' || upper(trim("Department"))) AS hash
                    FROM employees
                    WHERE "Department" IS NOT NULL AND btrim("Department") <> ''
                    GROUP BY "CompanyId", trim("Department"), upper(trim("Department"))
                ) existing_departments
                GROUP BY "CompanyId", normalized_name, hash;

                UPDATE employees e
                SET "DepartmentId" = d."Id"
                FROM departments d
                WHERE e."CompanyId" = d."CompanyId"
                  AND e."Department" IS NOT NULL
                  AND btrim(e."Department") <> ''
                  AND d."NameNormalized" = upper(trim(e."Department"));
                """);

            migrationBuilder.DropColumn(
                name: "Department",
                table: "employees");

            migrationBuilder.CreateIndex(
                name: "IX_employees_DepartmentId",
                table: "employees",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_departments_CompanyId_NameNormalized",
                table: "departments",
                columns: new[] { "CompanyId", "NameNormalized" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_employees_departments_DepartmentId",
                table: "employees",
                column: "DepartmentId",
                principalTable: "departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "employees",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE employees e
                SET "Department" = d."Name"
                FROM departments d
                WHERE e."DepartmentId" = d."Id";
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_employees_departments_DepartmentId",
                table: "employees");

            migrationBuilder.DropTable(
                name: "departments");

            migrationBuilder.DropIndex(
                name: "IX_employees_DepartmentId",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "employees");

        }
    }
}
