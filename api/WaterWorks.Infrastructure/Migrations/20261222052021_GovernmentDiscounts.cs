using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GovernmentDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LegalBasis",
                table: "DiscountTypes",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "RequiresIdNumber",
                table: "DiscountTypes",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "BeneficiaryName",
                table: "DiscountEnrollments",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "IdNumber",
                table: "DiscountEnrollments",
                type: "varchar(50)",
                maxLength: 50,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountEnrollments_TenantId_DiscountTypeId_IdNumber",
                table: "DiscountEnrollments",
                columns: new[] { "TenantId", "DiscountTypeId", "IdNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DiscountEnrollments_TenantId_DiscountTypeId_IdNumber",
                table: "DiscountEnrollments");

            migrationBuilder.DropColumn(
                name: "LegalBasis",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "RequiresIdNumber",
                table: "DiscountTypes");

            migrationBuilder.DropColumn(
                name: "BeneficiaryName",
                table: "DiscountEnrollments");

            migrationBuilder.DropColumn(
                name: "IdNumber",
                table: "DiscountEnrollments");
        }
    }
}
