using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WalkingOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "Zones",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "Routes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Everything was listed by name until now: number it that way, so no list changes until someone moves a place.
            migrationBuilder.Sql("""
                UPDATE `Zones` z
                JOIN (SELECT `Id`, ROW_NUMBER() OVER (PARTITION BY `TenantId`, `BarangayId` ORDER BY `Name`, `Code`) n FROM `Zones`) o ON o.`Id` = z.`Id`
                SET z.`SortOrder` = o.n * 10;
                """);
            migrationBuilder.Sql("""
                UPDATE `Routes` r
                JOIN (SELECT `Id`, ROW_NUMBER() OVER (PARTITION BY `TenantId`, `ZoneId` ORDER BY `Name`, `Code`) n FROM `Routes`) o ON o.`Id` = r.`Id`
                SET r.`SortOrder` = o.n * 10;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "Zones");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "Routes");
        }
    }
}
