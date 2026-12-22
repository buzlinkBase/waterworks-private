using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FlexibleCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Base",
                table: "Surcharges",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Water")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ConsumptionRule",
                table: "DiscountTypes",
                type: "varchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "OnlyIfBillAtMost")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "ConsumerChargeId",
                table: "BillLines",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateTable(
                name: "ConsumerCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ConsumerId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Bills = table.Column<int>(type: "int", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumerCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsumerCharges_Consumers_ConsumerId",
                        column: x => x.ConsumerId,
                        principalTable: "Consumers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DiscountWaivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    DiscountTypeId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    SurchargeId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Status = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TenantId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountWaivers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscountWaivers_DiscountTypes_DiscountTypeId",
                        column: x => x.DiscountTypeId,
                        principalTable: "DiscountTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscountWaivers_Surcharges_SurchargeId",
                        column: x => x.SurchargeId,
                        principalTable: "Surcharges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_BillLines_TenantId_ConsumerChargeId",
                table: "BillLines",
                columns: new[] { "TenantId", "ConsumerChargeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsumerCharges_ConsumerId",
                table: "ConsumerCharges",
                column: "ConsumerId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumerCharges_TenantId_ConsumerId",
                table: "ConsumerCharges",
                columns: new[] { "TenantId", "ConsumerId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsumerCharges_TenantId_DeletedAt",
                table: "ConsumerCharges",
                columns: new[] { "TenantId", "DeletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountWaivers_DiscountTypeId",
                table: "DiscountWaivers",
                column: "DiscountTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountWaivers_SurchargeId",
                table: "DiscountWaivers",
                column: "SurchargeId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountWaivers_TenantId_DeletedAt",
                table: "DiscountWaivers",
                columns: new[] { "TenantId", "DeletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountWaivers_TenantId_DiscountTypeId_SurchargeId",
                table: "DiscountWaivers",
                columns: new[] { "TenantId", "DiscountTypeId", "SurchargeId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsumerCharges");

            migrationBuilder.DropTable(
                name: "DiscountWaivers");

            migrationBuilder.DropIndex(
                name: "IX_BillLines_TenantId_ConsumerChargeId",
                table: "BillLines");

            migrationBuilder.DropColumn(
                name: "Base",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "ConsumptionRule",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "ConsumerChargeId",
                table: "BillLines");
        }
    }
}
