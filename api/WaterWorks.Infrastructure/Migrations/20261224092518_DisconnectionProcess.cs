using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DisconnectionProcess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FinalCharge",
                table: "DisconnectionOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FinalChargeDetail",
                table: "DisconnectionOrders",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "FinalChargeEntryId",
                table: "DisconnectionOrders",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<decimal>(
                name: "FinalUsage",
                table: "DisconnectionOrders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "MeterAssignmentId",
                table: "DisconnectionOrders",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            // Every order so far was made for unpaid bills.
            migrationBuilder.AddColumn<string>(
                name: "ReasonKind",
                table: "DisconnectionOrders",
                type: "varchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "UnpaidBills")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReconnectionRequestedAt",
                table: "DisconnectionOrders",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnreadableReason",
                table: "DisconnectionOrders",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DisconnectionVisits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    VisitedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Result = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RecordedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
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
                    table.PrimaryKey("PK_DisconnectionVisits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DisconnectionVisits_DisconnectionOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "DisconnectionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DisconnectionOrders_TenantId_MeterAssignmentId",
                table: "DisconnectionOrders",
                columns: new[] { "TenantId", "MeterAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DisconnectionVisits_OrderId",
                table: "DisconnectionVisits",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_DisconnectionVisits_TenantId_DeletedAt",
                table: "DisconnectionVisits",
                columns: new[] { "TenantId", "DeletedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DisconnectionVisits");

            migrationBuilder.DropIndex(
                name: "IX_DisconnectionOrders_TenantId_MeterAssignmentId",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "FinalCharge",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "FinalChargeDetail",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "FinalChargeEntryId",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "FinalUsage",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "MeterAssignmentId",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "ReasonKind",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "ReconnectionRequestedAt",
                table: "DisconnectionOrders");

            migrationBuilder.DropColumn(
                name: "UnreadableReason",
                table: "DisconnectionOrders");
        }
    }
}
