using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SharedMaterialsAndEmployees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Materials",
                type: "varchar(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(30)",
                oldMaxLength: 30)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "Materials",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<DateTime>(
                name: "SharedChangedAt",
                table: "Materials",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                table: "Materials",
                type: "char(36)",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<DateTime>(
                name: "ItemsLinkedAt",
                table: "LocationProfiles",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmployeeChangedAt",
                table: "CrewMembers",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EmployeeId",
                table: "CrewMembers",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<bool>(
                name: "HasLeft",
                table: "CrewMembers",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MaterialCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Code = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SharedChangedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialCategories", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MaterialUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Code = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SharedChangedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialUnits", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            // The units and categories typed in so far become records of their own, one for each location's distinct text.
            migrationBuilder.Sql("""
                INSERT INTO MaterialUnits (Id, Code, Name, IsActive, Status, TenantId, CreatedAt)
                SELECT UUID(), u.Code, u.Name, 1, u.Status, u.TenantId, UTC_TIMESTAMP(6)
                FROM (SELECT TenantId, UPPER(LEFT(TRIM(Unit), 16)) AS Code, MIN(TRIM(Unit)) AS Name, MIN(Status) AS Status FROM Materials GROUP BY TenantId, UPPER(LEFT(TRIM(Unit), 16))) u;
                """);
            migrationBuilder.Sql("UPDATE Materials m JOIN MaterialUnits u ON u.TenantId = m.TenantId AND u.Code = UPPER(LEFT(TRIM(m.Unit), 16)) SET m.UnitId = u.Id;");
            migrationBuilder.Sql("""
                INSERT INTO MaterialCategories (Id, Code, Name, IsActive, Status, TenantId, CreatedAt)
                SELECT UUID(), CONCAT('CAT-', ROW_NUMBER() OVER (PARTITION BY c.TenantId ORDER BY c.Name)), c.Name, 1, c.Status, c.TenantId, UTC_TIMESTAMP(6)
                FROM (SELECT TenantId, MIN(TRIM(Category)) AS Name, MIN(Status) AS Status FROM Materials WHERE TRIM(COALESCE(Category, '')) <> '' GROUP BY TenantId, TRIM(Category)) c;
                """);
            migrationBuilder.Sql("UPDATE Materials m JOIN MaterialCategories c ON c.TenantId = m.TenantId AND c.Name = TRIM(m.Category) SET m.CategoryId = c.Id;");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Materials");

            migrationBuilder.DropColumn(
                name: "Unit",
                table: "Materials");

            migrationBuilder.CreateIndex(
                name: "IX_Materials_CategoryId",
                table: "Materials",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Materials_UnitId",
                table: "Materials",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_CrewMembers_TenantId_EmployeeId",
                table: "CrewMembers",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialCategories_TenantId_Code",
                table: "MaterialCategories",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaterialCategories_TenantId_DeletedAt",
                table: "MaterialCategories",
                columns: new[] { "TenantId", "DeletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialUnits_TenantId_Code",
                table: "MaterialUnits",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaterialUnits_TenantId_DeletedAt",
                table: "MaterialUnits",
                columns: new[] { "TenantId", "DeletedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Materials_MaterialCategories_CategoryId",
                table: "Materials",
                column: "CategoryId",
                principalTable: "MaterialCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Materials_MaterialUnits_UnitId",
                table: "Materials",
                column: "UnitId",
                principalTable: "MaterialUnits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Materials",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "Materials",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.Sql("UPDATE Materials m JOIN MaterialUnits u ON u.Id = m.UnitId LEFT JOIN MaterialCategories c ON c.Id = m.CategoryId SET m.Unit = u.Code, m.Category = c.Name;");

            migrationBuilder.DropForeignKey(
                name: "FK_Materials_MaterialCategories_CategoryId",
                table: "Materials");

            migrationBuilder.DropForeignKey(
                name: "FK_Materials_MaterialUnits_UnitId",
                table: "Materials");

            migrationBuilder.DropTable(
                name: "MaterialCategories");

            migrationBuilder.DropTable(
                name: "MaterialUnits");

            migrationBuilder.DropIndex(
                name: "IX_Materials_CategoryId",
                table: "Materials");

            migrationBuilder.DropIndex(
                name: "IX_Materials_UnitId",
                table: "Materials");

            migrationBuilder.DropIndex(
                name: "IX_CrewMembers_TenantId_EmployeeId",
                table: "CrewMembers");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "Materials");

            migrationBuilder.DropColumn(
                name: "SharedChangedAt",
                table: "Materials");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "Materials");

            migrationBuilder.DropColumn(
                name: "ItemsLinkedAt",
                table: "LocationProfiles");

            migrationBuilder.DropColumn(
                name: "EmployeeChangedAt",
                table: "CrewMembers");

            migrationBuilder.DropColumn(
                name: "EmployeeId",
                table: "CrewMembers");

            migrationBuilder.DropColumn(
                name: "HasLeft",
                table: "CrewMembers");

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Materials",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(32)",
                oldMaxLength: 32)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}
