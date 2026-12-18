using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class DisconnectionOrderConfig : IEntityTypeConfiguration<DisconnectionOrder>
{
    public void Configure(EntityTypeBuilder<DisconnectionOrder> b)
    {
        b.Property(x => x.OrderNumber).HasMaxLength(40);
        b.Property(x => x.Reason).HasMaxLength(200);
        b.Property(x => x.AmountDue).HasPrecision(18, 2);
        b.Property(x => x.ReconnectionFee).HasPrecision(18, 2);
        b.Property(x => x.FinalReading).HasPrecision(12, 3);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.Property(x => x.DisconnectedBy).HasMaxLength(200);
        b.Property(x => x.ReconnectionRequestedBy).HasMaxLength(200);
        b.Property(x => x.ReconnectedBy).HasMaxLength(200);
        b.Property(x => x.OrderState).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.OrderNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.OrderState });
    }
}

public class AccountClosureConfig : IEntityTypeConfiguration<AccountClosure>
{
    public void Configure(EntityTypeBuilder<AccountClosure> b)
    {
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.ClosedBy).HasMaxLength(200);
        b.Property(x => x.BalanceBefore).HasPrecision(18, 2);
        b.Property(x => x.DepositHeld).HasPrecision(18, 2);
        b.Property(x => x.DepositApplied).HasPrecision(18, 2);
        b.Property(x => x.DepositRefunded).HasPrecision(18, 2);
        b.Property(x => x.FinalReading).HasPrecision(12, 3);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
    }
}
