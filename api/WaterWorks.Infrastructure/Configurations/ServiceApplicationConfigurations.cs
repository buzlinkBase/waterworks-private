using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class FeeTypeConfig : IEntityTypeConfiguration<FeeType>
{
    public void Configure(EntityTypeBuilder<FeeType> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class ConnectionFeeConfig : IEntityTypeConfiguration<ConnectionFee>
{
    public void Configure(EntityTypeBuilder<ConnectionFee> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne(x => x.FeeType).WithMany().HasForeignKey(x => x.FeeTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ServiceApplicationConfig : IEntityTypeConfiguration<ServiceApplication>
{
    public void Configure(EntityTypeBuilder<ServiceApplication> b)
    {
        b.Property(x => x.ApplicationNumber).HasMaxLength(40);
        b.Property(x => x.ApplicantName).HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.ContactNo).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.RequestedMeterSize).HasMaxLength(32);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.InspectedBy).HasMaxLength(200);
        b.Property(x => x.InspectionNotes).HasMaxLength(1000);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.Property(x => x.InstalledBy).HasMaxLength(200);
        b.Property(x => x.InitialReading).HasPrecision(12, 3);
        b.Property(x => x.ApplicationState).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Route).WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ExistingConsumer).WithMany().HasForeignKey(x => x.ExistingConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.AfterConsumer).WithMany().HasForeignKey(x => x.AfterConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ApplicationNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ApplicationState });
    }
}

public class ServiceApplicationFeeConfig : IEntityTypeConfiguration<ServiceApplicationFee>
{
    public void Configure(EntityTypeBuilder<ServiceApplicationFee> b)
    {
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne(x => x.Application).WithMany(a => a.Fees).HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.ApplicationId });
    }
}
