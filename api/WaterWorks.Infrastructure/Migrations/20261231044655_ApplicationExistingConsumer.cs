using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ApplicationExistingConsumer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExistingConsumerId",
                table: "ServiceApplications",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceApplications_ExistingConsumerId",
                table: "ServiceApplications",
                column: "ExistingConsumerId");

            migrationBuilder.AddForeignKey(
                name: "FK_ServiceApplications_Consumers_ExistingConsumerId",
                table: "ServiceApplications",
                column: "ExistingConsumerId",
                principalTable: "Consumers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ServiceApplications_Consumers_ExistingConsumerId",
                table: "ServiceApplications");

            migrationBuilder.DropIndex(
                name: "IX_ServiceApplications_ExistingConsumerId",
                table: "ServiceApplications");

            migrationBuilder.DropColumn(
                name: "ExistingConsumerId",
                table: "ServiceApplications");
        }
    }
}
