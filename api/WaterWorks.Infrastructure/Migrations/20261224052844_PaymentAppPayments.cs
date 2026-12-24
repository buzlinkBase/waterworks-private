using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaymentAppPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "CashSessionId",
                table: "Payments",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci",
                oldClrType: typeof(Guid),
                oldType: "char(36)")
                .OldAnnotation("Relational:Collation", "ascii_general_ci");

            migrationBuilder.AddColumn<Guid>(
                name: "ImportBatchId",
                table: "Payments",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedByUserId",
                table: "Payments",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<bool>(
                name: "IsBiller",
                table: "PaymentChannels",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_TenantId_ImportBatchId",
                table: "Payments",
                columns: new[] { "TenantId", "ImportBatchId" });

            // Every payment so far was taken at the counter, by the cashier of its session.
            migrationBuilder.Sql("""
                UPDATE `Payments` p JOIN `CashSessions` s ON s.`Id` = p.`CashSessionId` SET p.`ReceivedByUserId` = s.`CashierUserId`;
                """);

            // A location gets the payment apps a new one starts with; one it already has becomes a payment app.
            foreach (var (code, name, order) in new[] { ("GCASH", "GCash", 1), ("MAYA", "Maya", 2), ("BAYAD", "Bayad", 3), ("MLHUILLIER", "M Lhuillier", 4) })
            {
                migrationBuilder.Sql($"""
                    UPDATE `PaymentChannels` SET `IsBiller` = 1 WHERE `IsCash` = 0 AND (`Code` = '{code}' OR `Name` = '{name}');
                    """);
                migrationBuilder.Sql($"""
                    INSERT INTO `PaymentChannels` (`Id`, `Code`, `Name`, `IsCash`, `IsBiller`, `SortOrder`, `IsActive`, `Status`, `TenantId`, `CreatedAt`)
                    SELECT UUID(), '{code}', '{name}', 0, 1, {order} + COALESCE((SELECT MAX(o.`SortOrder`) FROM `PaymentChannels` o WHERE o.`TenantId` = p.`TenantId` AND o.`IsBiller` = 0), 0), 1, 'Active', p.`TenantId`, UTC_TIMESTAMP(6)
                    FROM (SELECT DISTINCT `TenantId` FROM `LocationProfiles` WHERE `DeletedAt` IS NULL) p
                    WHERE NOT EXISTS (SELECT 1 FROM `PaymentChannels` c WHERE c.`TenantId` = p.`TenantId` AND (c.`Code` = '{code}' OR c.`Name` = '{name}'));
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_TenantId_ImportBatchId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReceivedByUserId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "IsBiller",
                table: "PaymentChannels");

            migrationBuilder.AlterColumn<Guid>(
                name: "CashSessionId",
                table: "Payments",
                type: "char(36)",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                collation: "ascii_general_ci",
                oldClrType: typeof(Guid),
                oldType: "char(36)",
                oldNullable: true)
                .OldAnnotation("Relational:Collation", "ascii_general_ci");
        }
    }
}
