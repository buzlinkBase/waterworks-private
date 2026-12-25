using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FeeTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FeeTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Code = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsDeposit = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeTypes", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "FeeTypeId",
                table: "ConnectionFees",
                type: "char(36)",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                collation: "ascii_general_ci");

            // Each fee so far carried its own name: it becomes a fee type under the same id, and the fee points to it.
            migrationBuilder.Sql("""
                INSERT INTO `FeeTypes` (`Id`, `Code`, `Name`, `IsDeposit`, `SortOrder`, `IsActive`, `Status`, `TenantId`, `CreatedAt`, `DeletedAt`)
                SELECT `Id`, `Code`, `Name`, `IsDeposit`, `SortOrder`, 1, 'Active', `TenantId`, `CreatedAt`, `DeletedAt` FROM `ConnectionFees`;
                """);
            migrationBuilder.Sql("UPDATE `ConnectionFees` SET `FeeTypeId` = `Id`;");

            // A location already set up also gets the fee types a new one starts with, unless it has its own of that code or name.
            foreach (var (code, name, deposit, order) in new[] { ("CONN", "Connection fee", 0, 1), ("METER", "Water meter", 0, 2), ("INSTALL", "Installation fee", 0, 3), ("INSPECT", "Inspection fee", 0, 4), ("DEPOSIT", "Meter deposit", 1, 5) })
                migrationBuilder.Sql($"""
                    INSERT INTO `FeeTypes` (`Id`, `Code`, `Name`, `IsDeposit`, `SortOrder`, `IsActive`, `Status`, `TenantId`, `CreatedAt`)
                    SELECT UUID(), '{code}', '{name}', {deposit}, {order} + (SELECT COUNT(*) FROM `ConnectionFees` o WHERE o.`TenantId` = p.`TenantId`), 1, 'Active', p.`TenantId`, UTC_TIMESTAMP(6)
                    FROM (SELECT DISTINCT `TenantId` FROM `LocationProfiles` WHERE `DeletedAt` IS NULL) p
                    WHERE NOT EXISTS (SELECT 1 FROM `FeeTypes` t WHERE t.`TenantId` = p.`TenantId` AND (t.`Code` = '{code}' OR (t.`Name` = '{name}' AND t.`DeletedAt` IS NULL)));
                    """);

            migrationBuilder.DropIndex(
                name: "IX_ConnectionFees_TenantId_Code",
                table: "ConnectionFees");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "ConnectionFees");

            migrationBuilder.DropColumn(
                name: "IsDeposit",
                table: "ConnectionFees");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "ConnectionFees");

            migrationBuilder.CreateIndex(
                name: "IX_ConnectionFees_FeeTypeId",
                table: "ConnectionFees",
                column: "FeeTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_FeeTypes_TenantId_Code",
                table: "FeeTypes",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeTypes_TenantId_DeletedAt",
                table: "FeeTypes",
                columns: new[] { "TenantId", "DeletedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_ConnectionFees_FeeTypes_FeeTypeId",
                table: "ConnectionFees",
                column: "FeeTypeId",
                principalTable: "FeeTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "ConnectionFees",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "IsDeposit",
                table: "ConnectionFees",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "ConnectionFees",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            // A code was one fee's: when several fees share a type, only the first keeps it.
            migrationBuilder.Sql("""
                UPDATE `ConnectionFees` f JOIN `FeeTypes` t ON t.`Id` = f.`FeeTypeId`
                JOIN (SELECT `Id`, ROW_NUMBER() OVER (PARTITION BY `FeeTypeId` ORDER BY `Id`) n FROM `ConnectionFees`) r ON r.`Id` = f.`Id`
                SET f.`Name` = t.`Name`, f.`IsDeposit` = t.`IsDeposit`, f.`Code` = IF(r.n = 1, t.`Code`, RIGHT(REPLACE(f.`Id`, '-', ''), 16));
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_ConnectionFees_FeeTypes_FeeTypeId",
                table: "ConnectionFees");

            migrationBuilder.DropTable(
                name: "FeeTypes");

            migrationBuilder.DropIndex(
                name: "IX_ConnectionFees_FeeTypeId",
                table: "ConnectionFees");

            migrationBuilder.DropColumn(
                name: "FeeTypeId",
                table: "ConnectionFees");

            migrationBuilder.CreateIndex(
                name: "IX_ConnectionFees_TenantId_Code",
                table: "ConnectionFees",
                columns: new[] { "TenantId", "Code" },
                unique: true);
        }
    }
}
