using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class UserNotificationConfig : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Body).HasMaxLength(600);
        b.Property(x => x.Path).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.UserId, x.SentAt });
    }
}

public class InterruptionEmailConfig : IEntityTypeConfiguration<InterruptionEmail>
{
    public void Configure(EntityTypeBuilder<InterruptionEmail> b)
    {
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne(x => x.Interruption).WithMany().HasForeignKey(x => x.InterruptionId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.InterruptionId, x.Email }).IsUnique();
    }
}
