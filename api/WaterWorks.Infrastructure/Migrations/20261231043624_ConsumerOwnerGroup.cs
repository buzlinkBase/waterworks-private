using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConsumerOwnerGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerGroupId",
                table: "Consumers",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_Consumers_TenantId_OwnerGroupId",
                table: "Consumers",
                columns: new[] { "TenantId", "OwnerGroupId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Consumers_TenantId_OwnerGroupId",
                table: "Consumers");

            migrationBuilder.DropColumn(
                name: "OwnerGroupId",
                table: "Consumers");
        }
    }
}
