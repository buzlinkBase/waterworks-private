using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaterWorks.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkingMetersBackInStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A meter taken off in working condition used to stay "Removed", which nothing could install again: it is stock.
            // Left alone: meters still on someone, and those imported with an account already closed (nobody here took them off).
            migrationBuilder.Sql("""
                UPDATE `Meters` m SET m.`MeterState` = 'InStock'
                WHERE m.`MeterState` = 'Removed'
                  AND NOT EXISTS (SELECT 1 FROM `MeterAssignments` a WHERE a.`MeterId` = m.`Id` AND a.`ToDate` IS NULL AND a.`DeletedAt` IS NULL)
                  AND NOT EXISTS (SELECT 1 FROM `MeterAssignments` a JOIN `Consumers` c ON c.`Id` = a.`ConsumerId`
                                  WHERE a.`MeterId` = m.`Id` AND a.`DeletedAt` IS NULL AND c.`ConsumerState` = 'Closed'
                                    AND NOT EXISTS (SELECT 1 FROM `AccountClosures` x WHERE x.`ConsumerId` = c.`Id` AND x.`DeletedAt` IS NULL));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The meters stay in stock: the version before could install those too.
        }
    }
}
