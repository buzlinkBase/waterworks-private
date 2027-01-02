using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class ProblemTypeConfig : IEntityTypeConfiguration<ProblemType>
{
    public void Configure(EntityTypeBuilder<ProblemType> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.DefaultPriority).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Checklist).HasMaxLength(2000);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class ProblemTypeTargetConfig : IEntityTypeConfiguration<ProblemTypeTarget>
{
    public void Configure(EntityTypeBuilder<ProblemTypeTarget> b)
    {
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.ProblemType).WithMany(t => t.Targets).HasForeignKey(x => x.ProblemTypeId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class MaterialUnitConfig : IEntityTypeConfiguration<MaterialUnit>
{
    public void Configure(EntityTypeBuilder<MaterialUnit> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class MaterialCategoryConfig : IEntityTypeConfiguration<MaterialCategory>
{
    public void Configure(EntityTypeBuilder<MaterialCategory> b)
    {
        b.Property(x => x.Code).HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class MaterialConfig : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> b)
    {
        b.Property(x => x.Code).HasMaxLength(32);
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.UnitCost).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class CrewConfig : IEntityTypeConfiguration<Crew>
{
    public void Configure(EntityTypeBuilder<Crew> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(500);
    }
}

public class CrewMemberConfig : IEntityTypeConfiguration<CrewMember>
{
    public void Configure(EntityTypeBuilder<CrewMember> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.HourlyRate).HasPrecision(18, 2);
        b.HasOne(x => x.Crew).WithMany(c => c.Members).HasForeignKey(x => x.CrewId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.UserId });
        b.HasIndex(x => new { x.TenantId, x.EmployeeId });
    }
}

public class AssetConfig : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> b)
    {
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Condition).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.Property(x => x.Specification).HasMaxLength(200);
        b.Property(x => x.Manufacturer).HasMaxLength(100);
        b.Property(x => x.SerialNo).HasMaxLength(100);
        b.Property(x => x.Cost).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class JobOrderConfig : IEntityTypeConfiguration<JobOrder>
{
    public void Configure(EntityTypeBuilder<JobOrder> b)
    {
        b.Property(x => x.JobNumber).HasMaxLength(40);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        // Two people doing the same step at once: the second finds it done.
        b.Property(x => x.JobState).HasConversion<string>().HasMaxLength(16).IsConcurrencyToken();
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.Property(x => x.ContactName).HasMaxLength(200);
        b.Property(x => x.ContactNo).HasMaxLength(100);
        b.Property(x => x.EstimatedCost).HasPrecision(18, 2);
        b.Property(x => x.ActualCost).HasPrecision(18, 2);
        b.Property(x => x.ApprovedCost).HasPrecision(18, 2);
        b.Property(x => x.RequestedBy).HasMaxLength(200);
        b.Property(x => x.DecidedBy).HasMaxLength(200);
        b.Property(x => x.DecisionReason).HasMaxLength(500);
        b.Property(x => x.TechnicianName).HasMaxLength(200);
        b.Property(x => x.StartedBy).HasMaxLength(200);
        b.Property(x => x.HoldReason).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.HoldNote).HasMaxLength(500);
        b.Property(x => x.DoneBy).HasMaxLength(200);
        b.Property(x => x.Cause).HasMaxLength(100);
        b.Property(x => x.ActionTaken).HasMaxLength(1000);
        b.Property(x => x.WaterLost).HasPrecision(12, 3);
        b.Property(x => x.WaterUnitCost).HasPrecision(18, 2);
        b.Property(x => x.OldMeterNo).HasMaxLength(64);
        b.Property(x => x.OldMeterReading).HasPrecision(12, 3);
        b.Property(x => x.NewMeterNo).HasMaxLength(64);
        b.Property(x => x.MeterLastCharge).HasPrecision(18, 2);
        b.Property(x => x.VerifiedBy).HasMaxLength(200);
        b.Property(x => x.VerificationNote).HasMaxLength(500);
        b.HasOne(x => x.ProblemType).WithMany().HasForeignKey(x => x.ProblemTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Crew).WithMany().HasForeignKey(x => x.CrewId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.JobNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.JobState });
        b.HasIndex(x => new { x.TenantId, x.ReportedAt });
        // One job for each date of a schedule, however many servers look at it.
        b.HasIndex(x => new { x.TenantId, x.PlanId, x.PlanDueOn }).IsUnique();
    }
}

public class JobOrderTaskConfig : IEntityTypeConfiguration<JobOrderTask>
{
    public void Configure(EntityTypeBuilder<JobOrderTask> b)
    {
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.DoneBy).HasMaxLength(200);
        b.HasOne(x => x.JobOrder).WithMany(j => j.Tasks).HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class JobOrderLineConfig : IEntityTypeConfiguration<JobOrderLine>
{
    public void Configure(EntityTypeBuilder<JobOrderLine> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Unit).HasMaxLength(20);
        b.Property(x => x.UnitCost).HasPrecision(18, 2);
        b.Property(x => x.Planned).HasPrecision(12, 3);
        b.Property(x => x.Used).HasPrecision(12, 3);
        b.HasOne(x => x.JobOrder).WithMany(j => j.Lines).HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Material).WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class JobOrderEventConfig : IEntityTypeConfiguration<JobOrderEvent>
{
    public void Configure(EntityTypeBuilder<JobOrderEvent> b)
    {
        b.Property(x => x.By).HasMaxLength(200);
        b.Property(x => x.Action).HasMaxLength(60);
        b.Property(x => x.FromState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ToState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasOne(x => x.JobOrder).WithMany(j => j.Events).HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class JobOrderChargeConfig : IEntityTypeConfiguration<JobOrderCharge>
{
    public void Configure(EntityTypeBuilder<JobOrderCharge> b)
    {
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.ChargedBy).HasMaxLength(200);
        b.Property(x => x.CancelledBy).HasMaxLength(200);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.HasOne(x => x.JobOrder).WithMany(j => j.Charges).HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ServiceRequestConfig : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> b)
    {
        b.Property(x => x.RequestNumber).HasMaxLength(40);
        b.Property(x => x.RequestState).HasConversion<string>().HasMaxLength(16).IsConcurrencyToken();
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.Property(x => x.ReporterName).HasMaxLength(200);
        b.Property(x => x.ReporterContact).HasMaxLength(100);
        b.Property(x => x.TakenBy).HasMaxLength(200);
        b.Property(x => x.AcknowledgedBy).HasMaxLength(200);
        b.Property(x => x.ResolvedBy).HasMaxLength(200);
        b.Property(x => x.Resolution).HasMaxLength(500);
        b.HasOne(x => x.ProblemType).WithMany().HasForeignKey(x => x.ProblemTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.JobOrder).WithMany(j => j.Requests).HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.RequestNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.RequestState });
        b.HasIndex(x => new { x.TenantId, x.ReportedAt });
    }
}

public class MaintenancePlanConfig : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.Unit).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Checklist).HasMaxLength(2000);
        b.Property(x => x.EstimatedCost).HasPrecision(18, 2);
        b.HasOne(x => x.ProblemType).WithMany().HasForeignKey(x => x.ProblemTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Crew).WithMany().HasForeignKey(x => x.CrewId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.IsActive, x.NextDueOn });
    }
}

public class WaterInterruptionConfig : IEntityTypeConfiguration<WaterInterruption>
{
    public void Configure(EntityTypeBuilder<WaterInterruption> b)
    {
        b.Property(x => x.InterruptionNumber).HasMaxLength(40);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.InterruptionState).HasConversion<string>().HasMaxLength(16).IsConcurrencyToken();
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.Areas).HasMaxLength(1000);
        b.Property(x => x.Advice).HasMaxLength(1000);
        b.Property(x => x.RecordedBy).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne(x => x.JobOrder).WithMany().HasForeignKey(x => x.JobOrderId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.LocationName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.InterruptionNumber }).IsUnique();
    }
}

public class WaterInterruptionZoneConfig : IEntityTypeConfiguration<WaterInterruptionZone>
{
    public void Configure(EntityTypeBuilder<WaterInterruptionZone> b)
    {
        b.HasOne(x => x.Interruption).WithMany(i => i.Zones).HasForeignKey(x => x.InterruptionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
    }
}
