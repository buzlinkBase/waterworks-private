using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

// Rules shared by these tables: unique rules include TenantId (two locations may use the same code),
// parents are never deleted out from under their children (Restrict), money is decimal(18,2).

public class BarangayConfig : IEntityTypeConfiguration<Barangay>
{
    public void Configure(EntityTypeBuilder<Barangay> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class ZoneConfig : IEntityTypeConfiguration<Zone>
{
    public void Configure(EntityTypeBuilder<Zone> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasOne(x => x.Barangay).WithMany().HasForeignKey(x => x.BarangayId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.BarangayId, x.Code }).IsUnique();
    }
}

public class RouteConfig : IEntityTypeConfiguration<Route>
{
    public void Configure(EntityTypeBuilder<Route> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ZoneId, x.Code }).IsUnique();
    }
}

public class MeterBrandConfig : IEntityTypeConfiguration<MeterBrand>
{
    public void Configure(EntityTypeBuilder<MeterBrand> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class ConsumerConfig : IEntityTypeConfiguration<Consumer>
{
    public void Configure(EntityTypeBuilder<Consumer> b)
    {
        b.Property(x => x.AccountNo).HasMaxLength(32);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.ContactNo).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.CareOf).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.ConsumerState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Route).WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.AccountNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.RouteId, x.Sequence });
        b.HasIndex(x => new { x.TenantId, x.ZoneId });
        b.HasIndex(x => new { x.TenantId, x.BarangayId });
        b.HasIndex(x => new { x.TenantId, x.Name });
        b.HasIndex(x => new { x.TenantId, x.OwnerGroupId });
    }
}

public class MeterConfig : IEntityTypeConfiguration<Meter>
{
    public void Configure(EntityTypeBuilder<Meter> b)
    {
        b.Property(x => x.MeterNo).HasMaxLength(50);
        b.Property(x => x.Size).HasMaxLength(16);
        b.Property(x => x.Remarks).HasMaxLength(500);
        b.Property(x => x.MeterState).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Brand).WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.MeterNo }).IsUnique();
    }
}

public class MeterAssignmentConfig : IEntityTypeConfiguration<MeterAssignment>
{
    public void Configure(EntityTypeBuilder<MeterAssignment> b)
    {
        b.Property(x => x.InitialReading).HasPrecision(12, 3);
        b.Property(x => x.FinalReading).HasPrecision(12, 3);
        b.Property(x => x.UnreadableReason).HasMaxLength(200);
        b.Property(x => x.LastUsage).HasPrecision(12, 3);
        b.Property(x => x.LastCharge).HasPrecision(18, 2);
        b.Property(x => x.LastChargeDetail).HasMaxLength(2000);
        // Two people ending it at the same time must not both charge its last usage.
        b.Property(x => x.ToDate).IsConcurrencyToken();
        b.HasOne(x => x.Consumer).WithMany(c => c.MeterAssignments).HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Meter).WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.MeterId });
    }
}

public class MeterConditionLogConfig : IEntityTypeConfiguration<MeterConditionLog>
{
    public void Configure(EntityTypeBuilder<MeterConditionLog> b)
    {
        b.Property(x => x.FromState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ToState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.ChangedBy).HasMaxLength(200);
        b.HasOne(x => x.Meter).WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.MeterId, x.ChangedAt });
    }
}

public class LedgerEntryConfig : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.Debit).HasPrecision(18, 2);
        b.Property(x => x.Credit).HasPrecision(18, 2);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId, x.EntryDate });
        b.HasIndex(x => new { x.TenantId, x.ImportBatchId });
        b.HasIndex(x => new { x.TenantId, x.ReversesEntryId });
    }
}

public class ImportBatchConfig : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> b)
    {
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Kind).HasMaxLength(32);
        b.Property(x => x.FileName).HasMaxLength(260);
        b.HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
    }
}
