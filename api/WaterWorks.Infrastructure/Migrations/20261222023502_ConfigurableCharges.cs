using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConfigurableCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Surcharges",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "longtext")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "Surcharges",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(65,30)");

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveFrom",
                table: "Surcharges",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                table: "Surcharges",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaxAmount",
                table: "Surcharges",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Method",
                table: "Surcharges",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Fixed")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "MinAmount",
                table: "Surcharges",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClassificationId",
                table: "PenaltyRules",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveFrom",
                table: "PenaltyRules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                table: "PenaltyRules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelTemplate",
                table: "PenaltyRules",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "MaxAmount",
                table: "PenaltyRules",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinAmount",
                table: "PenaltyRules",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "PenaltyRules",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "Penalty")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "PenaltyRules",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AppliesTo",
                table: "DiscountTypes",
                type: "varchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "WaterCharge")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "CanStack",
                table: "DiscountTypes",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveFrom",
                table: "DiscountTypes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                table: "DiscountTypes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LabelTemplate",
                table: "DiscountTypes",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "MaxAmountPerBill",
                table: "DiscountTypes",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "DiscountTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PenaltyRuleId",
                table: "BillLines",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyRules_ClassificationId",
                table: "PenaltyRules",
                column: "ClassificationId");

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyRules_TenantId_Name",
                table: "PenaltyRules",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_BillLines_TenantId_PenaltyRuleId",
                table: "BillLines",
                columns: new[] { "TenantId", "PenaltyRuleId" });

            migrationBuilder.AddForeignKey(
                name: "FK_PenaltyRules_Classifications_ClassificationId",
                table: "PenaltyRules",
                column: "ClassificationId",
                principalTable: "Classifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // The location's existing rule keeps working, now named "Penalty", and the penalty lines already billed
            // point at it, so a once-only rule still knows what it has charged.
            migrationBuilder.Sql(
                "UPDATE BillLines SET PenaltyRuleId = (SELECT r.Id FROM PenaltyRules r WHERE r.TenantId = BillLines.TenantId ORDER BY r.CreatedAt LIMIT 1) " +
                "WHERE Kind = 'Penalty' AND PenaltyRuleId IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PenaltyRules_Classifications_ClassificationId",
                table: "PenaltyRules");

            migrationBuilder.DropIndex(
                name: "IX_PenaltyRules_ClassificationId",
                table: "PenaltyRules");

            migrationBuilder.DropIndex(
                name: "IX_PenaltyRules_TenantId_Name",
                table: "PenaltyRules");

            migrationBuilder.DropIndex(
                name: "IX_BillLines_TenantId_PenaltyRuleId",
                table: "BillLines");

            migrationBuilder.DropColumn(
                name: "EffectiveFrom",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "MaxAmount",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "Method",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "MinAmount",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "ClassificationId",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "EffectiveFrom",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "LabelTemplate",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "MaxAmount",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "MinAmount",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "PenaltyRules");

            migrationBuilder.DropColumn(
                name: "AppliesTo",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "CanStack",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "EffectiveFrom",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "LabelTemplate",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "MaxAmountPerBill",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "PenaltyRuleId",
                table: "BillLines");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Surcharges",
                type: "longtext",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldMaxLength: 100)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "Surcharges",
                type: "decimal(65,30)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);
        }
    }
}
