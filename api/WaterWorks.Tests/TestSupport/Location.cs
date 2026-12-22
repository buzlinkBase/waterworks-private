using Microsoft.Extensions.Logging.Abstractions;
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
    public INumberSeriesService Numbers { get; }
    public StructureService Structure { get; }
    public MasterDataService Master { get; }
    public ConsumerService Consumers { get; }
    public MeterService Meters { get; }
    public ConsumerImportService Import { get; }
    public RateService Rates { get; }
    public PeriodService Periods { get; }
    public ReadingService Readings { get; }
    public BillRunService BillRuns { get; }
    public ReceivablesService Receivables { get; }
    public CashieringService Cashiering { get; }
    public DiscountService Discounts { get; }
    public PenaltyService Penalties { get; }
    public AdjustmentService Adjustments { get; }
    public ApprovalService Approvals { get; }
    public DisconnectionService Disconnections { get; }
    public ApplicationService Applications { get; }
    public AccountClosureService Closures { get; }
    public ConsumerActivityService Activity { get; }
    public FakeUser User { get; } = new();
    public FakeDirectory Directory { get; } = new();
    public FakeOutbox Outbox { get; } = new();
    public ApprovalEngine Engine { get; }
    public ApprovalWorkflowService Workflows { get; }
    public ApprovalDelegationService Delegations { get; }
    public Clock Time { get; } = new(DateTimeOffset.Parse("2026-12-18T08:00:00Z"));

    private Location(TestDatabase database, Guid tenantId)
    {
        Tenant = new FakeTenantProvider(tenantId);
        Db = database.Create(Tenant);
        Numbers = new NumberSeriesService(Db);
        Structure = new StructureService(Db);
        Master = new MasterDataService(Db);
        Consumers = new ConsumerService(Db, Numbers);
        Meters = new MeterService(Db, User, Time);
        Import = new ConsumerImportService(Db, Numbers, Time);
        Rates = new RateService(Db, Time);
        Periods = new PeriodService(Db, Time, User);
        Readings = new ReadingService(Db, User, Time);
        BillRuns = new BillRunService(Db, Numbers, User, Time);
        Receivables = new ReceivablesService(Db);
        Cashiering = new CashieringService(Db, Numbers, Receivables, User, Time);
        Engine = new ApprovalEngine(Db, User, Directory, Outbox, Time);
        Workflows = new ApprovalWorkflowService(Db, Directory);
        Delegations = new ApprovalDelegationService(Db, Directory, User, Time);
        Discounts = new DiscountService(Db, User, Time, Engine);
        Penalties = new PenaltyService(Db);
        Adjustments = new AdjustmentService(Db, Numbers, User, Time, Engine);
        Approvals = new ApprovalService(Db, Engine, User, Time);
        Disconnections = new DisconnectionService(Db, Numbers, User, Time, Engine);
        Closures = new AccountClosureService(Db, User, Time);
        Activity = new ConsumerActivityService(Db);
        Applications = new ApplicationService(Db, Numbers, Consumers, Meters, Receivables, User, Time, Engine);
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

    public sealed class FakeOutbox : IApprovalOutbox
    {
        public List<ApprovalNotice> Notices { get; } = [];
        public void Add(ApprovalNotice notice) => Notices.Add(notice);
    }

    public sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    public static async Task<Location> CreateAsync(TestDatabase? database = null, Guid? tenantId = null, bool setUp = true)
    {
        var location = new Location(database ?? new TestDatabase(), tenantId ?? DefaultTenant);
        if (setUp) await new LocationSetupService(location.Db, location.Tenant, TimeProvider.System, NullLogger<LocationSetupService>.Instance).SetupAsync(default);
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
