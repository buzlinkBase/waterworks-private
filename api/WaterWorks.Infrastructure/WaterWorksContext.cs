using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Onepunch.AuditEngine.EntityFrameworkCore;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure;

/// <summary>
/// The one database of Water Works, shared by every location. Tenancy: every entity has a TenantId,
/// the filter below confines each query to <see cref="CurrentTenantId"/>, and
/// <see cref="ApplyTenantInterceptor"/> (registered with the context) stamps it on insert.
/// </summary>
public class WaterWorksContext : DbContext, ICurrentTenantContext
{
    private readonly ITenantProvider? _tenantProvider;

    public WaterWorksContext(DbContextOptions<WaterWorksContext> options, ITenantProvider? tenantProvider = null) : base(options)
    {
        _tenantProvider = tenantProvider;
    }

    /// <summary>Read by the global query filters on every query.</summary>
    public Guid CurrentTenantId => _tenantProvider?.TenantId ?? Guid.Empty;

    /// <summary>On while a change received from the Admin app is saved, so it isn't sent back.</summary>
    public bool ReceivingShared { get; set; }

    public DbSet<SharedChange> SharedChanges => Set<SharedChange>();
    public DbSet<LocationProfile> LocationProfiles => Set<LocationProfile>();
    public DbSet<LocationSetting> LocationSettings => Set<LocationSetting>();
    public DbSet<Classification> Classifications => Set<Classification>();
    public DbSet<NumberSeries> NumberSeries => Set<NumberSeries>();
    public DbSet<PaymentChannel> PaymentChannels => Set<PaymentChannel>();
    public DbSet<Barangay> Barangays => Set<Barangay>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<Route> Routes => Set<Route>();
    public DbSet<MeterBrand> MeterBrands => Set<MeterBrand>();
    public DbSet<Consumer> Consumers => Set<Consumer>();
    public DbSet<Meter> Meters => Set<Meter>();
    public DbSet<MeterAssignment> MeterAssignments => Set<MeterAssignment>();
    public DbSet<MeterConditionLog> MeterConditionLogs => Set<MeterConditionLog>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<RateSet> RateSets => Set<RateSet>();
    public DbSet<RateTier> RateTiers => Set<RateTier>();
    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();
    public DbSet<ReadingSchedule> ReadingSchedules => Set<ReadingSchedule>();
    public DbSet<Reading> Readings => Set<Reading>();
    public DbSet<BillRun> BillRuns => Set<BillRun>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillLine> BillLines => Set<BillLine>();
    public DbSet<BillCoveredMonth> BillCoveredMonths => Set<BillCoveredMonth>();
    public DbSet<BillException> BillExceptions => Set<BillException>();
    public DbSet<DisconnectionOrder> DisconnectionOrders => Set<DisconnectionOrder>();
    public DbSet<PaymentPromise> PaymentPromises => Set<PaymentPromise>();
    public DbSet<DisconnectionVisit> DisconnectionVisits => Set<DisconnectionVisit>();
    public DbSet<FeeType> FeeTypes => Set<FeeType>();
    public DbSet<ConnectionFee> ConnectionFees => Set<ConnectionFee>();
    public DbSet<AccountClosure> AccountClosures => Set<AccountClosure>();
    public DbSet<BillDispute> BillDisputes => Set<BillDispute>();
    public DbSet<Surcharge> Surcharges => Set<Surcharge>();
    public DbSet<ChargePreset> ChargePresets => Set<ChargePreset>();
    public DbSet<ServiceApplication> ServiceApplications => Set<ServiceApplication>();
    public DbSet<ServiceApplicationFee> ServiceApplicationFees => Set<ServiceApplicationFee>();
    public DbSet<ConnectionTransfer> ConnectionTransfers => Set<ConnectionTransfer>();
    public DbSet<ConnectionTransferCharge> ConnectionTransferCharges => Set<ConnectionTransferCharge>();
    public DbSet<Adjustment> Adjustments => Set<Adjustment>();
    public DbSet<PenaltyRule> PenaltyRules => Set<PenaltyRule>();
    public DbSet<EarlyPaymentRule> EarlyPaymentRules => Set<EarlyPaymentRule>();
    public DbSet<DiscountType> DiscountTypes => Set<DiscountType>();
    public DbSet<DiscountWaiver> DiscountWaivers => Set<DiscountWaiver>();
    public DbSet<ConsumerCharge> ConsumerCharges => Set<ConsumerCharge>();
    public DbSet<ConsumerDeposit> ConsumerDeposits => Set<ConsumerDeposit>();
    public DbSet<DiscountEnrollment> DiscountEnrollments => Set<DiscountEnrollment>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<WaterSource> WaterSources => Set<WaterSource>();
    public DbSet<ProductionLog> ProductionLogs => Set<ProductionLog>();
    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();

    public DbSet<ProblemType> ProblemTypes => Set<ProblemType>();
    public DbSet<ProblemTypeTarget> ProblemTypeTargets => Set<ProblemTypeTarget>();
    public DbSet<MaterialUnit> MaterialUnits => Set<MaterialUnit>();
    public DbSet<MaterialCategory> MaterialCategories => Set<MaterialCategory>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Crew> Crews => Set<Crew>();
    public DbSet<CrewMember> CrewMembers => Set<CrewMember>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<JobOrder> JobOrders => Set<JobOrder>();
    public DbSet<JobOrderTask> JobOrderTasks => Set<JobOrderTask>();
    public DbSet<JobOrderLine> JobOrderLines => Set<JobOrderLine>();
    public DbSet<JobOrderEvent> JobOrderEvents => Set<JobOrderEvent>();
    public DbSet<JobOrderCharge> JobOrderCharges => Set<JobOrderCharge>();
    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();
    public DbSet<WaterInterruption> WaterInterruptions => Set<WaterInterruption>();
    public DbSet<WaterInterruptionZone> WaterInterruptionZones => Set<WaterInterruptionZone>();
    public DbSet<InterruptionEmail> InterruptionEmails => Set<InterruptionEmail>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();

    public DbSet<ApprovalWorkflow> ApprovalWorkflows => Set<ApprovalWorkflow>();
    public DbSet<ApprovalWorkflowStep> ApprovalWorkflowSteps => Set<ApprovalWorkflowStep>();
    public DbSet<ApprovalStepApprover> ApprovalStepApprovers => Set<ApprovalStepApprover>();
    public DbSet<ApprovalInstance> ApprovalInstances => Set<ApprovalInstance>();
    public DbSet<ApprovalAction> ApprovalActions => Set<ApprovalAction>();
    public DbSet<ApprovalDelegation> ApprovalDelegations => Set<ApprovalDelegation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WaterWorksContext).Assembly);
        // The shared audit trail table (who changed what, before and after).
        modelBuilder.ApplyAuditEngineModel();
        // One model for every location: the tenant is read per query, not baked into the model.
        modelBuilder.ApplyTenantAndDateFilters(this);

        // Every query filters on TenantId + DeletedAt, so every tenant entity gets an index covering it.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(IEntityTenant).IsAssignableFrom(entityType.ClrType)) continue;
            if (entityType.FindProperty(nameof(ITimeStamp.DeletedAt)) == null) continue;

            modelBuilder.Entity(entityType.ClrType)
                .HasIndex(nameof(IEntityTenant.TenantId), nameof(ITimeStamp.DeletedAt));
        }
    }
}
