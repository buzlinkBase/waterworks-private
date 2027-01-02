using Microsoft.Extensions.Logging.Abstractions;
using WaterWorks.Core;
using WaterWorks.Core.Import;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.TestSupport;

/// <summary>A set-up location with the services on one context, as one request would have them.</summary>
public sealed class Location : IAsyncDisposable
{
    public static readonly Guid DefaultTenant = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    public FakeTenantProvider Tenant { get; }
    public WaterWorksContext Db { get; }
    public IUnitOfWorkService Uow { get; }
    public INumberSeriesService Numbers { get; }
    public StructureService Structure { get; }
    public MasterDataService Master { get; }
    public ConsumerService Consumers { get; }
    public MeterService Meters { get; }
    public ConsumerImportService Import { get; }
    public MasterImportService Masters { get; }
    public RateService Rates { get; }
    public PeriodService Periods { get; }
    public ReadingService Readings { get; }
    public BillRunService BillRuns { get; }
    public ReceivablesService Receivables { get; }
    public CashieringService Cashiering { get; }
    public BillerPaymentService Billers { get; }
    public DiscountService Discounts { get; }
    public PenaltyService Penalties { get; }
    public AdjustmentService Adjustments { get; }
    public ApprovalService Approvals { get; }
    public DisconnectionService Disconnections { get; }
    public PaymentPromiseService Promises { get; }
    public ApplicationService Applications { get; }
    public WaterWorks.Core.Transfers.TransferService Transfers { get; }
    public AccountClosureService Closures { get; }
    public WaterWorks.Core.Maintenance.MaintenanceListService Lists { get; }
    public WaterWorks.Core.Maintenance.AssetService Assets { get; }
    public WaterWorks.Core.Maintenance.ServiceRequestService Requests { get; }
    public WaterWorks.Core.Maintenance.JobOrderService Jobs { get; }
    public WaterWorks.Core.Maintenance.MaintenancePlanService Plans { get; }
    public WaterWorks.Core.Maintenance.InterruptionService Interruptions { get; }
    public ConsumerActivityService Activity { get; }
    public FakeUser User { get; } = new();
    public FakeDirectory Directory { get; } = new();
    public FakeEmployees Employees { get; } = new();
    public WaterWorks.Tests.Reports.FakeMailer Mailer { get; } = new();
    public FakeOutbox Outbox { get; } = new();
    public ApprovalEngine Engine { get; }
    public ApprovalWorkflowService Workflows { get; }
    public ApprovalDelegationService Delegations { get; }
    public Clock Time { get; } = new(DateTimeOffset.Parse("2026-12-18T08:00:00Z"));

    private Location(TestDatabase database, Guid tenantId)
    {
        Tenant = new FakeTenantProvider(tenantId);
        Db = database.Create(Tenant);
        Uow = new UnitOfWorkService(Db);
        Numbers = new NumberSeriesService(Uow);
        Structure = new StructureService(Uow);
        Master = new MasterDataService(Uow);
        Consumers = new ConsumerService(Uow, Numbers, Time);
        Readings = new ReadingService(Uow, User, Time);
        Meters = new MeterService(Uow, User, Time, Readings);
        Import = new ConsumerImportService(Uow, Numbers, Time);
        Masters = new MasterImportService(Uow, User, Time);
        Rates = new RateService(Uow, Time);
        Periods = new PeriodService(Uow, Time, User);
        BillRuns = new BillRunService(Uow, Numbers, User, Time);
        Receivables = new ReceivablesService(Uow);
        Cashiering = new CashieringService(Uow, Numbers, Receivables, User, Time);
        Billers = new BillerPaymentService(Uow, Numbers, User, Time);
        Engine = new ApprovalEngine(Uow, User, Directory, Outbox, Time);
        Workflows = new ApprovalWorkflowService(Uow, Directory);
        Delegations = new ApprovalDelegationService(Uow, Directory, User, Time);
        Discounts = new DiscountService(Uow, User, Time, Engine);
        Penalties = new PenaltyService(Uow);
        Adjustments = new AdjustmentService(Uow, Numbers, User, Time, Engine, Receivables);
        Approvals = new ApprovalService(Uow, Engine, User, Time);
        Disconnections = new DisconnectionService(Uow, Numbers, User, Time, Engine);
        Promises = new PaymentPromiseService(Uow, User, Time);
        Transfers = new WaterWorks.Core.Transfers.TransferService(Uow, Numbers, Receivables, User, Time, Engine);
        Closures = new AccountClosureService(Uow, User, Time);
        Lists = new WaterWorks.Core.Maintenance.MaintenanceListService(Uow, Directory, Employees);
        Assets = new WaterWorks.Core.Maintenance.AssetService(Uow);
        Requests = new WaterWorks.Core.Maintenance.ServiceRequestService(Uow, Numbers, User, Time);
        Jobs = new WaterWorks.Core.Maintenance.JobOrderService(Uow, Numbers, Receivables, User, Time, Engine, Directory, Employees);
        Plans = new WaterWorks.Core.Maintenance.MaintenancePlanService(Uow, Numbers, User, Time);
        Interruptions = new WaterWorks.Core.Maintenance.InterruptionService(Uow, Numbers, User, Time, Directory, Mailer);
        Activity = new ConsumerActivityService(Uow);
        Applications = new ApplicationService(Uow, Numbers, Consumers, Meters, Receivables, User, Time, Engine, Adjustments);
    }

    /// <summary>A material in a unit of its own code, added when it isn't there yet.</summary>
    public async Task<WaterWorks.Core.Maintenance.MaterialDto> AddMaterialAsync(string code, string name, string unit, decimal cost)
    {
        var counted = (await Lists.GetUnitsAsync(default)).FirstOrDefault(u => u.Code == unit.ToUpperInvariant()) ?? await Lists.AddUnitAsync(new(unit, unit), default);
        return await Lists.SaveMaterialAsync(null, new(code, name, null, counted.Id, cost), default);
    }

    public sealed class FakeUser : ICurrentUser
    {
        public Guid? UserId { get; set; } = Guid.Parse("99999999-1111-1111-1111-111111111111");
        public string? Name { get; set; } = "cashier@example.com";
        public IReadOnlyCollection<string> Roles { get; set; } = [];
        public bool IsOwnerOrAdmin => Roles.Contains("Owner") || Roles.Contains("Admin");

        /// <summary>Null: every permission.</summary>
        public HashSet<string>? Permissions { get; set; }

        public bool Can(string permission) => Permissions?.Contains(permission) ?? true;
    }

    public sealed class FakeDirectory : IMemberDirectory
    {
        public List<Member> Members { get; } = [];
        public Task<IReadOnlyList<Member>> GetAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<Member>>(Members);
    }

    public sealed class FakeEmployees : WaterWorks.Core.Maintenance.IEmployeeDirectory
    {
        public List<WaterWorks.Core.Maintenance.Employee> People { get; } = [];
        public string? Refusal { get; set; }
        public Task<IReadOnlyList<WaterWorks.Core.Maintenance.Employee>> SearchAsync(string? search, CancellationToken token) => Refusal is not null ? throw new WaterWorks.Core.Common.RuleException(Refusal)
            : Task.FromResult<IReadOnlyList<WaterWorks.Core.Maintenance.Employee>>(People.Where(p => p.Name.Contains(search ?? "", StringComparison.OrdinalIgnoreCase)).ToList());
        public async Task<WaterWorks.Core.Maintenance.Employee?> FindAsync(Guid id, CancellationToken token) => (await SearchAsync(null, token)).FirstOrDefault(p => p.Id == id);
    }

    public sealed class FakeOutbox : IApprovalOutbox
    {
        public List<ApprovalNotice> Notices { get; } = [];
        public void Add(ApprovalNotice notice) => Notices.Add(notice);
    }

    public sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }

    /// <param name="vat">Keep the VAT a new location starts with. Off by default, so other tests check their own charges alone.</param>
    /// <param name="lateAndEarly">Keep the late charge and the early payment discount a new location starts with. Off by default, for the same reason.</param>
    /// <param name="rates">Keep the water rates a new location starts with. Off by default, for the same reason.</param>
    public static async Task<Location> CreateAsync(TestDatabase? database = null, Guid? tenantId = null, bool setUp = true, bool vat = false, bool lateAndEarly = false, bool rates = false)
    {
        var location = new Location(database ?? new TestDatabase(), tenantId ?? DefaultTenant);
        if (setUp) await new LocationSetupService(location.Uow, location.Tenant, TimeProvider.System, NullLogger<LocationSetupService>.Instance).SetupAsync(default);
        if (setUp && !vat)
        {
            location.Db.Surcharges.RemoveRange(location.Db.Surcharges.Where(s => s.IsVat));
            await location.Db.SaveChangesAsync();
        }
        if (setUp && !lateAndEarly)
        {
            location.Db.PenaltyRules.RemoveRange(location.Db.PenaltyRules);
            location.Db.EarlyPaymentRules.RemoveRange(location.Db.EarlyPaymentRules);
            await location.Db.SaveChangesAsync();
        }
        if (setUp && !rates)
        {
            location.Db.RateTiers.RemoveRange(location.Db.RateTiers);
            location.Db.RateSets.RemoveRange(location.Db.RateSets);
            await location.Db.SaveChangesAsync();
        }
        return location;
    }

    /// <summary>Enrolls as someone else, so the usual test user may approve it.</summary>
    public async Task<EnrollmentDto> EnrollByClerkAsync(EnrollRequest request, CancellationToken token)
    {
        var (id, name) = (User.UserId, User.Name);
        User.UserId = Guid.Parse("99999999-2222-2222-2222-222222222222");
        try { return await Discounts.EnrollAsync(request, token); }
        finally { User.UserId = id; User.Name = name; }
    }

    /// <summary>A fee of the schedule for this fee type, which is added when the location has none of that code or name.</summary>
    public async Task<FeeDto> AddFeeAsync(string code, string name, decimal amount, bool isDeposit = false, Guid? classificationId = null)
    {
        var type = (await Master.GetFeeTypesAsync(default)).FirstOrDefault(f => f.Code == code || f.Name == name)
            ?? await Master.SaveFeeTypeAsync(null, new FeeTypeRequest(code, name, isDeposit), default);
        return await Applications.SaveFeeAsync(null, new FeeRequest(type.Id, amount, classificationId, true), default);
    }

    /// <summary>One barangay, zone and route, ready for consumers.</summary>
    public async Task<RouteDto> AddRouteAsync(string barangay = "Poblacion", string zone = "Zone 1", string route = "Route A")
    {
        var b = (await Structure.GetBarangaysAsync(default)).FirstOrDefault(x => x.Name == barangay)
            ?? await Structure.SaveBarangayAsync(null, new BarangayRequest(Slug(barangay), barangay), default);
        var z = (await Structure.GetZonesAsync(b.Id, default)).FirstOrDefault(x => x.Name == zone)
            ?? await Structure.SaveZoneAsync(null, new ZoneRequest(b.Id, Slug(zone), zone), default);
        return (await Structure.GetRoutesAsync(z.Id, default)).FirstOrDefault(x => x.Name == route)
            ?? await Structure.SaveRouteAsync(null, new RouteRequest(z.Id, Slug(route), route), default);
    }

    public Task<Classification> ResidentialAsync() => Task.FromResult(Db.Classifications.First(c => c.Code == "RES"));

    public async Task<ConsumerDetail> AddConsumerAsync(string name, RouteDto route, string? accountNo = null)
    {
        var classification = await ResidentialAsync();
        return await Consumers.CreateAsync(new ConsumerRequest(accountNo, name, "Purok 1", null, null, null, classification.Id, route.Id, null, null, null, null), default);
    }

    private static string Slug(string text) => new string(text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    public ValueTask DisposeAsync() => Db.DisposeAsync();
}
