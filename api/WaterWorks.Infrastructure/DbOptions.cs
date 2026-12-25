using BuzlinkRepository;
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

    /// <summary>
    /// What happens to every row on every save, as in HRIS. Used by the API and by the tests.
    /// <list type="bullet">
    /// <item><see cref="SoftDeleteInterceptor"/>: fills in CreatedAt on insert and UpdatedAt on update, and
    /// turns a delete into DeletedAt (except for <see cref="IDisableSoftDelete"/> entities, which are really deleted).</item>
    /// <item><see cref="ApplyTenantInterceptor"/>: fills in TenantId on insert.</item>
    /// </list>
    /// </summary>
    public static TBuilder AddWaterWorksInterceptors<TBuilder>(this TBuilder builder, ITenantProvider tenant)
        where TBuilder : DbContextOptionsBuilder
    {
        // First, so what it adds is stamped by the other two like any other row.
        builder.AddInterceptors(new SharedRecordInterceptor(), new SoftDeleteInterceptor(), new ApplyTenantInterceptor(tenant));
        return builder;
    }
}
