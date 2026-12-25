using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class DiscountTypeConfig : IEntityTypeConfiguration<DiscountType>
{
    public void Configure(EntityTypeBuilder<DiscountType> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Value).HasPrecision(18, 4);
        b.Property(x => x.MaxConsumption).HasPrecision(18, 3);
        b.Property(x => x.RequiredDocuments).HasMaxLength(1000);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.AppliesTo).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.ConsumptionRule).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.MaxAmountPerBill).HasPrecision(18, 2);
        b.Property(x => x.LabelTemplate).HasMaxLength(200);
        b.Property(x => x.LegalBasis).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class DiscountWaiverConfig : IEntityTypeConfiguration<DiscountWaiver>
{
    public void Configure(EntityTypeBuilder<DiscountWaiver> b)
    {
        b.HasOne(x => x.DiscountType).WithMany(t => t.Waivers).HasForeignKey(x => x.DiscountTypeId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Surcharge).WithMany().HasForeignKey(x => x.SurchargeId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.DiscountTypeId, x.SurchargeId }).IsUnique();
    }
}

public class DiscountEnrollmentConfig : IEntityTypeConfiguration<DiscountEnrollment>
{
    public void Configure(EntityTypeBuilder<DiscountEnrollment> b)
    {
        b.Property(x => x.EnrollmentState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.DocumentsReceived).HasMaxLength(1000);
        b.Property(x => x.IdNumber).HasMaxLength(50);
        b.Property(x => x.BeneficiaryName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.DiscountTypeId, x.IdNumber });
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.DiscountType).WithMany().HasForeignKey(x => x.DiscountTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.EnrollmentState, x.ValidTo });
    }
}

public class ConsumerDepositConfig : IEntityTypeConfiguration<ConsumerDeposit>
{
    public void Configure(EntityTypeBuilder<ConsumerDeposit> b)
    {
        b.Property(x => x.Description).HasMaxLength(100);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.ReceiptNo).HasMaxLength(50);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
    }
}

public class ConsumerChargeConfig : IEntityTypeConfiguration<ConsumerCharge>
{
    public void Configure(EntityTypeBuilder<ConsumerCharge> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
    }
}
