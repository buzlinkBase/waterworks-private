using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MeterTakeOffCharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "LastCharge",
                table: "MeterAssignments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastChargeDetail",
                table: "MeterAssignments",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "LastChargeEntryId",
                table: "MeterAssignments",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<decimal>(
                name: "LastUsage",
                table: "MeterAssignments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnreadableReason",
                table: "MeterAssignments",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastCharge",
                table: "MeterAssignments");

            migrationBuilder.DropColumn(
                name: "LastChargeDetail",
                table: "MeterAssignments");

            migrationBuilder.DropColumn(
                name: "LastChargeEntryId",
                table: "MeterAssignments");

            migrationBuilder.DropColumn(
                name: "LastUsage",
                table: "MeterAssignments");

            migrationBuilder.DropColumn(
                name: "UnreadableReason",
                table: "MeterAssignments");
        }
    }
}
