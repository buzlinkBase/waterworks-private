using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class WaterSourceConfig : IEntityTypeConfiguration<WaterSource>
{
    public void Configure(EntityTypeBuilder<WaterSource> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProductionLogConfig : IEntityTypeConfiguration<ProductionLog>
{
    public void Configure(EntityTypeBuilder<ProductionLog> b)
    {
        b.Property(x => x.PreviousReading).HasPrecision(18, 3);
        b.Property(x => x.CurrentReading).HasPrecision(18, 3);
        b.Property(x => x.Volume).HasPrecision(18, 3);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.RecordedBy).HasMaxLength(200);
        b.HasOne(x => x.WaterSource).WithMany().HasForeignKey(x => x.WaterSourceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.BillingPeriodId, x.WaterSourceId }).IsUnique();
    }
}

public class ReportScheduleConfig : IEntityTypeConfiguration<ReportSchedule>
{
    public void Configure(EntityTypeBuilder<ReportSchedule> b)
    {
        b.Property(x => x.ReportKey).HasMaxLength(50);
        b.Property(x => x.Recipients).HasMaxLength(800);
        b.Property(x => x.LocationName).HasMaxLength(200);
        b.Property(x => x.CreatedBy).HasMaxLength(200);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.IsActive, x.DueAt });
    }
}
