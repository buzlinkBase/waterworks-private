using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

// Unique rules always include TenantId: two locations may use the same code or name.

public class LocationProfileConfig : IEntityTypeConfiguration<LocationProfile>
{
    public void Configure(EntityTypeBuilder<LocationProfile> b)
    {
        b.Property(x => x.SetupState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.SetupStep).HasMaxLength(32);
        b.Property(x => x.SetupError).HasMaxLength(1000);
        b.Property(x => x.BillHeader).HasMaxLength(500);
        b.Property(x => x.BillFooter).HasMaxLength(500);
        b.Property(x => x.MigrationCompletedBy).HasMaxLength(200);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

public class SharedChangeConfig : IEntityTypeConfiguration<SharedChange>
{
    public void Configure(EntityTypeBuilder<SharedChange> b)
    {
        b.HasIndex(x => x.CreatedAt);
    }
}

public class LocationSettingConfig : IEntityTypeConfiguration<LocationSetting>
{
    public void Configure(EntityTypeBuilder<LocationSetting> b)
    {
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).HasMaxLength(500);
        b.Property(x => x.Description).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
    }
}

public class ClassificationConfig : IEntityTypeConfiguration<Classification>
{
    public void Configure(EntityTypeBuilder<Classification> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class NumberSeriesConfig : IEntityTypeConfiguration<NumberSeries>
{
    public void Configure(EntityTypeBuilder<NumberSeries> b)
    {
        b.Property(x => x.Code).HasMaxLength(32);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Prefix).HasMaxLength(16);
        b.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class PaymentChannelConfig : IEntityTypeConfiguration<PaymentChannel>
{
    public void Configure(EntityTypeBuilder<PaymentChannel> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}
