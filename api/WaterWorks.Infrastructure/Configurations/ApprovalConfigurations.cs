using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class ApprovalWorkflowConfig : IEntityTypeConfiguration<ApprovalWorkflow>
{
    public void Configure(EntityTypeBuilder<ApprovalWorkflow> b)
    {
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.MinAmount).HasPrecision(18, 2);
        b.HasMany(x => x.Steps).WithOne().HasForeignKey(x => x.WorkflowId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.Type });
    }
}

public class ApprovalWorkflowStepConfig : IEntityTypeConfiguration<ApprovalWorkflowStep>
{
    public void Configure(EntityTypeBuilder<ApprovalWorkflowStep> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasMany(x => x.Approvers).WithOne().HasForeignKey(x => x.StepId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ApprovalStepApproverConfig : IEntityTypeConfiguration<ApprovalStepApprover>
{
    public void Configure(EntityTypeBuilder<ApprovalStepApprover> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.RoleName).HasMaxLength(100);
        b.Property(x => x.PermissionAction).HasMaxLength(32);
    }
}

public class ApprovalInstanceConfig : IEntityTypeConfiguration<ApprovalInstance>
{
    public void Configure(EntityTypeBuilder<ApprovalInstance> b)
    {
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
        // Two people finishing a request at once: the second write is refused instead of applying it twice.
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16).IsConcurrencyToken();
        b.Property(x => x.CurrentStep).IsConcurrencyToken();
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.Detail).HasMaxLength(1000);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.HasMany(x => x.Actions).WithOne().HasForeignKey(x => x.InstanceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.Type, x.RequestId });
        b.HasIndex(x => new { x.TenantId, x.State });
    }
}

public class ApprovalActionConfig : IEntityTypeConfiguration<ApprovalAction>
{
    public void Configure(EntityTypeBuilder<ApprovalAction> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ActorName).HasMaxLength(200);
        b.Property(x => x.Note).HasMaxLength(500);
    }
}

public class ApprovalDelegationConfig : IEntityTypeConfiguration<ApprovalDelegation>
{
    public void Configure(EntityTypeBuilder<ApprovalDelegation> b)
    {
        b.Property(x => x.FromName).HasMaxLength(200);
        b.Property(x => x.ToName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.ToUserId });
    }
}
