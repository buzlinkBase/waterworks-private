using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillDisputeMemo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AdjustmentId",
                table: "BillDisputes",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_BillDisputes_AdjustmentId",
                table: "BillDisputes",
                column: "AdjustmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_BillDisputes_Adjustments_AdjustmentId",
                table: "BillDisputes",
                column: "AdjustmentId",
                principalTable: "Adjustments",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BillDisputes_Adjustments_AdjustmentId",
                table: "BillDisputes");

            migrationBuilder.DropIndex(
                name: "IX_BillDisputes_AdjustmentId",
                table: "BillDisputes");

            migrationBuilder.DropColumn(
                name: "AdjustmentId",
                table: "BillDisputes");
        }
    }
}
