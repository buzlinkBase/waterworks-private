using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class PenaltyRuleConfig : IEntityTypeConfiguration<PenaltyRule>
{
    public void Configure(EntityTypeBuilder<PenaltyRule> b)
    {
        b.Property(x => x.Value).HasPrecision(18, 4);
        b.Property(x => x.CapPercent).HasPrecision(9, 2);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Recurrence).HasConversion<string>().HasMaxLength(16);
    }
}
