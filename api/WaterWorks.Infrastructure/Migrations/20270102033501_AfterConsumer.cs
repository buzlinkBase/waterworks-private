using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AfterConsumer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AfterConsumerId",
                table: "ServiceApplications",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceApplications_AfterConsumerId",
                table: "ServiceApplications",
                column: "AfterConsumerId");

            migrationBuilder.AddForeignKey(
                name: "FK_ServiceApplications_Consumers_AfterConsumerId",
                table: "ServiceApplications",
                column: "AfterConsumerId",
                principalTable: "Consumers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ServiceApplications_Consumers_AfterConsumerId",
                table: "ServiceApplications");

            migrationBuilder.DropIndex(
                name: "IX_ServiceApplications_AfterConsumerId",
                table: "ServiceApplications");

            migrationBuilder.DropColumn(
                name: "AfterConsumerId",
                table: "ServiceApplications");
        }
    }
}
