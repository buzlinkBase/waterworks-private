using Microsoft.EntityFrameworkCore;

namespace WaterWorks.Infrastructure;

public static class DbOptions
{
    /// <summary>Same server version HRIS targets (MySQL 8.4).</summary>
    public static readonly ServerVersion ServerVersion = new MySqlServerVersion(new Version(8, 4, 8));

    public static DbContextOptionsBuilder<WaterWorksContext> UseWaterWorksMySql(
        this DbContextOptionsBuilder<WaterWorksContext> builder, string connectionString) =>
        builder.UseMySql(connectionString, ServerVersion, x => x.MaxBatchSize(500));

    public static DbContextOptionsBuilder UseWaterWorksMySql(this DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseMySql(connectionString, ServerVersion, x => x.MaxBatchSize(500));
}
