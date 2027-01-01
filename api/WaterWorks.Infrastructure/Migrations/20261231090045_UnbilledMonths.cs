using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UnbilledMonths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CarryUnbilled",
                table: "BillingPeriods",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "UnbilledCount",
                table: "BillingPeriods",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "UnbilledReason",
                table: "BillingPeriods",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BillCoveredMonths",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    BillId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ConsumerId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    BillingPeriodId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ReadingId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    Usage = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillCoveredMonths", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillCoveredMonths_BillingPeriods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "BillingPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillCoveredMonths_Bills_BillId",
                        column: x => x.BillId,
                        principalTable: "Bills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_BillCoveredMonths_BillId",
                table: "BillCoveredMonths",
                column: "BillId");

            migrationBuilder.CreateIndex(
                name: "IX_BillCoveredMonths_BillingPeriodId",
                table: "BillCoveredMonths",
                column: "BillingPeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_BillCoveredMonths_TenantId_ConsumerId_BillingPeriodId",
                table: "BillCoveredMonths",
                columns: new[] { "TenantId", "ConsumerId", "BillingPeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_BillCoveredMonths_TenantId_DeletedAt",
                table: "BillCoveredMonths",
                columns: new[] { "TenantId", "DeletedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillCoveredMonths");

            migrationBuilder.DropColumn(
                name: "CarryUnbilled",
                table: "BillingPeriods");

            migrationBuilder.DropColumn(
                name: "UnbilledCount",
                table: "BillingPeriods");

            migrationBuilder.DropColumn(
                name: "UnbilledReason",
                table: "BillingPeriods");
        }
    }
}
