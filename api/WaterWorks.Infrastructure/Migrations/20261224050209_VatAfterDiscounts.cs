using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VatAfterDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // VAT is on the water charge after discounts, for seniors and PWD too.
            migrationBuilder.Sql("UPDATE `Surcharges` SET `Base` = 'NetWater' WHERE `IsVat` = 1 AND `Method` = 'Percent';");

            // No discount exempts from VAT: only the consumer's own VAT setting does.
            migrationBuilder.Sql("""
                UPDATE `DiscountWaivers` w JOIN `Surcharges` s ON s.`Id` = w.`SurchargeId`
                SET w.`DeletedAt` = UTC_TIMESTAMP(6)
                WHERE s.`IsVat` = 1 AND w.`DeletedAt` IS NULL;
                """);

            // Senior and PWD discounts are never given on top of another.
            migrationBuilder.Sql("""
                UPDATE `DiscountTypes` SET `CanStack` = 0
                WHERE `DeletedAt` IS NULL AND (UPPER(`Code`) IN ('SENIOR', 'SC', 'PWD') OR UPPER(`Name`) REGEXP '(^|[^A-Z])(SENIOR|PWD([^A-Z]|$))|DISABILIT');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data only: what each location had before isn't known any more.
        }
    }
}
