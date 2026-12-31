using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class EarlyPaymentRuleConfig : IEntityTypeConfiguration<EarlyPaymentRule>
{
    public void Configure(EntityTypeBuilder<EarlyPaymentRule> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Value).HasPrecision(18, 4);
        b.Property(x => x.MaxAmount).HasPrecision(18, 2);
        b.Property(x => x.Timing).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Name });
    }
}
