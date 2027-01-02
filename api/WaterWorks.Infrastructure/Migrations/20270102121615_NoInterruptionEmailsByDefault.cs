using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NoInterruptionEmailsByDefault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nobody has chosen yet: existing consumers start as new ones do, and get no emails until the office unticks it.
            migrationBuilder.Sql("UPDATE `Consumers` SET `NoInterruptionEmails` = TRUE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
