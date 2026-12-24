using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VatOnEveryBill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsVat",
                table: "Surcharges",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "VatExempt",
                table: "Consumers",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            // A location that already made its own VAT keeps its rate: it becomes the VAT, turned on and for every consumer.
            // Any other VAT of the same location is turned off, so nobody is charged it twice.
            migrationBuilder.Sql("""
                UPDATE `Surcharges` s
                JOIN (
                    SELECT `TenantId`, SUBSTRING(MIN(CONCAT(IF(`IsActive`, '0', '1'), `Id`)), 2) AS `Chosen`
                    FROM `Surcharges`
                    WHERE `DeletedAt` IS NULL AND UPPER(`Name`) REGEXP '(^|[^A-Z])E?-?VAT([^A-Z]|$)'
                    GROUP BY `TenantId`
                ) v ON v.`TenantId` = s.`TenantId`
                SET s.`IsVat` = (s.`Id` = v.`Chosen`), s.`IsActive` = (s.`Id` = v.`Chosen`),
                    s.`ClassificationId` = IF(s.`Id` = v.`Chosen`, NULL, s.`ClassificationId`)
                WHERE s.`DeletedAt` IS NULL AND UPPER(s.`Name`) REGEXP '(^|[^A-Z])E?-?VAT([^A-Z]|$)';
                """);

            // Every other location gets the standard one, as a new location does from its setup.
            migrationBuilder.Sql("""
                INSERT INTO `Surcharges` (`Id`, `Name`, `Method`, `Amount`, `Base`, `SortOrder`, `IsActive`, `IsVat`, `Status`, `TenantId`, `CreatedAt`)
                SELECT UUID(), 'E-VAT', 'Percent', 12, 'Water', 0, 1, 1, 'Active', p.`TenantId`, UTC_TIMESTAMP(6)
                FROM (SELECT DISTINCT `TenantId` FROM `LocationProfiles` WHERE `DeletedAt` IS NULL) p
                WHERE p.`TenantId` NOT IN (SELECT `TenantId` FROM `Surcharges` WHERE `IsVat` = 1 AND `DeletedAt` IS NULL);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsVat",
                table: "Surcharges");

            migrationBuilder.DropColumn(
                name: "VatExempt",
                table: "Consumers");
        }
    }
}
