using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class ConnectionTransferConfig : IEntityTypeConfiguration<ConnectionTransfer>
{
    public void Configure(EntityTypeBuilder<ConnectionTransfer> b)
    {
        b.Property(x => x.TransferNumber).HasMaxLength(40);
        // Two people doing the same step at once: the second finds it done, and nothing is charged twice.
        b.Property(x => x.TransferState).HasConversion<string>().HasMaxLength(16).IsConcurrencyToken();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.FromAddress).HasMaxLength(300);
        b.Property(x => x.FromRouteName).HasMaxLength(200);
        b.Property(x => x.FromLatitude).HasPrecision(9, 6);
        b.Property(x => x.FromLongitude).HasPrecision(9, 6);
        b.Property(x => x.ToAddress).HasMaxLength(300);
        b.Property(x => x.ToLatitude).HasPrecision(9, 6);
        b.Property(x => x.ToLongitude).HasPrecision(9, 6);
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.AppliedBy).HasMaxLength(200);
        b.Property(x => x.Documents).HasMaxLength(500);
        b.Property(x => x.OwedWhenRequested).HasPrecision(18, 2);
        b.Property(x => x.UnpaidException).HasMaxLength(300);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.InspectedBy).HasMaxLength(200);
        b.Property(x => x.InspectionNotes).HasMaxLength(1000);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.Property(x => x.MovedBy).HasMaxLength(200);
        b.Property(x => x.MoveNotes).HasMaxLength(500);
        b.Property(x => x.MoveReading).HasPrecision(12, 3);
        b.Property(x => x.UnreadableReason).HasMaxLength(200);
        b.Property(x => x.LastUsage).HasPrecision(12, 3);
        b.Property(x => x.LastCharge).HasPrecision(18, 2);
        b.Property(x => x.LastChargeDetail).HasMaxLength(2000);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ToRoute).WithMany().HasForeignKey(x => x.ToRouteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.TransferNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.TransferState });
    }
}

public class ConnectionTransferChargeConfig : IEntityTypeConfiguration<ConnectionTransferCharge>
{
    public void Configure(EntityTypeBuilder<ConnectionTransferCharge> b)
    {
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne(x => x.Transfer).WithMany(t => t.Charges).HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.Cascade);
    }
}
