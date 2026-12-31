using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure.Configurations;

public class RateSetConfig : IEntityTypeConfiguration<RateSet>
{
    public void Configure(EntityTypeBuilder<RateSet> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.Scope).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => new { x.TenantId, x.Scope, x.ScopeId, x.EffectiveFrom });
    }
}

public class RateTierConfig : IEntityTypeConfiguration<RateTier>
{
    public void Configure(EntityTypeBuilder<RateTier> b)
    {
        b.Property(x => x.MeterSize).HasMaxLength(16);
        b.Property(x => x.UpTo).HasPrecision(12, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.FixedAmount).HasPrecision(18, 2);
        b.HasOne(x => x.RateSet).WithMany(r => r.Tiers).HasForeignKey(x => x.RateSetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classification).WithMany().HasForeignKey(x => x.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.RateSetId });
    }
}

public class BillingPeriodConfig : IEntityTypeConfiguration<BillingPeriod>
{
    public void Configure(EntityTypeBuilder<BillingPeriod> b)
    {
        b.Ignore(x => x.Name);
        b.Ignore(x => x.LeftUnbilled);
        b.Property(x => x.UnbilledReason).HasMaxLength(500);
        b.Property(x => x.LockedBy).HasMaxLength(200);
        b.Property(x => x.UnlockedBy).HasMaxLength(200);
        b.Property(x => x.UnlockReason).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Month }).IsUnique();
    }
}

public class ReadingScheduleConfig : IEntityTypeConfiguration<ReadingSchedule>
{
    public void Configure(EntityTypeBuilder<ReadingSchedule> b)
    {
        b.Property(x => x.ReaderName).HasMaxLength(200);
        b.HasOne(x => x.BillingPeriod).WithMany(p => p.Schedules).HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.BillingPeriodId, x.ZoneId }).IsUnique();
    }
}

public class ReadingConfig : IEntityTypeConfiguration<Reading>
{
    public void Configure(EntityTypeBuilder<Reading> b)
    {
        b.Property(x => x.PreviousReading).HasPrecision(12, 3);
        b.Property(x => x.CurrentReading).HasPrecision(12, 3);
        b.Property(x => x.Consumption).HasPrecision(12, 3);
        b.Property(x => x.ReadingState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Flags).HasConversion<int>();
        b.Property(x => x.ReaderName).HasMaxLength(200);
        b.Property(x => x.Remarks).HasMaxLength(500);
        b.Property(x => x.UnreadReason).HasMaxLength(100);
        b.Property(x => x.RejectionReason).HasMaxLength(500);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.MeterAssignment).WithMany().HasForeignKey(x => x.MeterAssignmentId).OnDelete(DeleteBehavior.Restrict);
        // One reading per consumer and period; a retried upload carries the same ClientUuid.
        b.HasIndex(x => new { x.TenantId, x.ConsumerId, x.BillingPeriodId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BillingPeriodId, x.ReadingState });
        b.HasIndex(x => new { x.TenantId, x.ClientUuid });
    }
}

public class BillRunConfig : IEntityTypeConfiguration<BillRun>
{
    public void Configure(EntityTypeBuilder<BillRun> b)
    {
        b.Property(x => x.Scope).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        // One run per period and scope: generating again reuses it.
        b.HasIndex(x => new { x.TenantId, x.BillingPeriodId, x.Scope, x.ScopeId }).IsUnique();
    }
}

public class BillConfig : IEntityTypeConfiguration<Bill>
{
    public void Configure(EntityTypeBuilder<Bill> b)
    {
        b.Property(x => x.BillNumber).HasMaxLength(40);
        b.Property(x => x.BillState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.AccountNo).HasMaxLength(32);
        b.Property(x => x.ConsumerName).HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Classification).HasMaxLength(100);
        b.Property(x => x.RouteName).HasMaxLength(100);
        b.Property(x => x.ZoneName).HasMaxLength(100);
        b.Property(x => x.BarangayName).HasMaxLength(100);
        b.Property(x => x.MeterNo).HasMaxLength(50);
        b.Property(x => x.RateSetName).HasMaxLength(100);
        b.Property(x => x.Warnings).HasMaxLength(300);
        b.Property(x => x.PreviousReading).HasPrecision(12, 3);
        b.Property(x => x.CurrentReading).HasPrecision(12, 3);
        b.Property(x => x.Consumption).HasPrecision(12, 3);
        b.Property(x => x.CurrentCharges).HasPrecision(18, 2);
        b.Property(x => x.PreviousBalance).HasPrecision(18, 2);
        b.Property(x => x.TotalDue).HasPrecision(18, 2);
        b.HasOne(x => x.BillRun).WithMany().HasForeignKey(x => x.BillRunId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        // One bill per consumer and period, and a bill number is never used twice.
        b.HasIndex(x => new { x.TenantId, x.ConsumerId, x.BillingPeriodId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BillNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BillRunId, x.BillState });
        b.HasIndex(x => new { x.TenantId, x.BillingPeriodId, x.BillState });
    }
}

public class BillLineConfig : IEntityTypeConfiguration<BillLine>
{
    public void Configure(EntityTypeBuilder<BillLine> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => new { x.TenantId, x.SourceLedgerEntryId });
        b.HasIndex(x => new { x.TenantId, x.PenaltyRuleId });
        b.HasIndex(x => new { x.TenantId, x.ConsumerChargeId });
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.Quantity).HasPrecision(12, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne(x => x.Bill).WithMany(x => x.Lines).HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class BillCoveredMonthConfig : IEntityTypeConfiguration<BillCoveredMonth>
{
    public void Configure(EntityTypeBuilder<BillCoveredMonth> b)
    {
        b.Property(x => x.Usage).HasPrecision(12, 3);
        b.HasOne(x => x.Bill).WithMany(x => x.CoveredMonths).HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.BillingPeriod).WithMany().HasForeignKey(x => x.BillingPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ConsumerId, x.BillingPeriodId });
    }
}

public class BillExceptionConfig : IEntityTypeConfiguration<BillException>
{
    public void Configure(EntityTypeBuilder<BillException> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.AccountNo).HasMaxLength(32);
        b.Property(x => x.ConsumerName).HasMaxLength(200);
        b.Property(x => x.RouteName).HasMaxLength(100);
        b.Property(x => x.Message).HasMaxLength(300);
        b.HasOne(x => x.BillRun).WithMany().HasForeignKey(x => x.BillRunId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.BillRunId });
    }
}

public class CashSessionConfig : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> b)
    {
        b.Property(x => x.CashierName).HasMaxLength(200);
        b.Property(x => x.SessionState).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.OpeningFloat).HasPrecision(18, 2);
        b.Property(x => x.ExpectedCash).HasPrecision(18, 2);
        b.Property(x => x.CountedCash).HasPrecision(18, 2);
        b.Property(x => x.Variance).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.CashierUserId, x.SessionState });
        b.HasIndex(x => new { x.TenantId, x.BusinessDate });
    }
}

public class PaymentConfig : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.AdvanceAmount).HasPrecision(18, 2);
        b.Property(x => x.ReceiptNumber).HasMaxLength(40);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.PayorName).HasMaxLength(200);
        b.Property(x => x.IdempotencyKey).HasMaxLength(100);
        b.Property(x => x.ReceivedBy).HasMaxLength(200);
        b.Property(x => x.ReversalReason).HasMaxLength(500);
        b.Property(x => x.PaymentState).HasConversion<string>().HasMaxLength(16);
        b.HasOne(x => x.Consumer).WithMany().HasForeignKey(x => x.ConsumerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.CashSession).WithMany().HasForeignKey(x => x.CashSessionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Channel).WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        // An official receipt number is used once; a retried attempt carries the same key.
        b.HasIndex(x => new { x.TenantId, x.ReceiptNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ConsumerId });
        b.HasIndex(x => new { x.TenantId, x.CashSessionId });
        b.HasIndex(x => new { x.TenantId, x.ImportBatchId });
        b.HasIndex(x => new { x.TenantId, x.TransactionDate });
    }
}

public class PaymentAllocationConfig : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> b)
    {
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne(x => x.Payment).WithMany(p => p.Allocations).HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.PaymentId });
    }
}
