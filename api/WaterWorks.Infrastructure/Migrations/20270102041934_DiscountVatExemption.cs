using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DiscountVatExemption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "VatExempt",
                table: "ServiceApplications",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ExemptsVat",
                table: "DiscountTypes",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "VatExempt",
                table: "DiscountEnrollments",
                type: "tinyint(1)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VatExempt",
                table: "ServiceApplications");

            migrationBuilder.DropColumn(
                name: "ExemptsVat",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "VatExempt",
                table: "DiscountEnrollments");
        }
    }
}
