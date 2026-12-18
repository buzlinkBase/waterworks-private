using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class AdjustmentConfig : IEntityTypeConfiguration<Adjustment>
{
    public void Configure(EntityTypeBuilder<Adjustment> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.MemoNumber).HasMaxLength(40);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.AdjustmentState).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Bill).WithMany().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.MemoNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.AdjustmentState });
    }
}
