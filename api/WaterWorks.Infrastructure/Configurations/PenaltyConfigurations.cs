using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class PenaltyRuleConfig : IEntityTypeConfiguration<PenaltyRule>
{
    public void Configure(EntityTypeBuilder<PenaltyRule> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.LabelTemplate).HasMaxLength(200);
        b.Property(x => x.Value).HasPrecision(18, 4);
        b.Property(x => x.CapPercent).HasPrecision(9, 2);
        b.Property(x => x.MinAmount).HasPrecision(18, 2);
        b.Property(x => x.MaxAmount).HasPrecision(18, 2);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Recurrence).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Name });
    }
}

public class SurchargeConfig : IEntityTypeConfiguration<Surcharge>
{
    public void Configure(EntityTypeBuilder<Surcharge> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Amount).HasPrecision(18, 4);
        b.Property(x => x.MinAmount).HasPrecision(18, 2);
        b.Property(x => x.MaxAmount).HasPrecision(18, 2);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Base).HasConversion<string>().HasMaxLength(16);
    }
}

public class ChargePresetConfig : IEntityTypeConfiguration<ChargePreset>
{
    public void Configure(EntityTypeBuilder<ChargePreset> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Title).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.Values).HasColumnType("longtext");
        b.HasIndex(x => new { x.TenantId, x.Kind, x.SortOrder });
    }
}
