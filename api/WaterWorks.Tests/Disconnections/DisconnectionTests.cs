using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class DisconnectionTests
{
    private static readonly Guid Lister = Guid.Parse("99999999-1111-1111-1111-111111111111");
    private static readonly Guid Manager = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    internal sealed record Ctx(Location L, ConsumerDetail Ana, RouteDto Route, ChannelDto Cash);

    /// <summary>
    /// Ana's November 2026 bill (21 m³, 378.00, B-00000001) is posted and unpaid; its disconnection date, 28 November, is
    /// before today (18 December), so she is on the list.
    /// </summary>
    internal static async Task<Ctx> SetUpAsync(Location? existing = null)
    {
        var l = existing ?? await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 100m), default);
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        var period = await l.Periods.CreateAsync(2026, 11, default);
        await l.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 5),
            new DateOnly(2026, 11, 8), new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 28)), default);
        var outcome = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(ana.Id, 121m, null, null, null, null)]), default)).Single();
        await l.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);
        await l.BillRuns.PostAsync(run.Id, default);
        return new Ctx(l, ana, route, (await l.Cashiering.GetChannelsAsync(default)).Single(c => c.Code == "CASH"));
    }

    private static void Become(Location l, Guid id, string name) { l.User.UserId = id; l.User.Name = name; }

    private static async Task PayAsync(Ctx c, decimal amount)
    {
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    /// <summary>Lists Ana as the lister, then approves as a manager.</summary>
    private static async Task<OrderDto> ApprovedAsync(Ctx c)
    {
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        Become(c.L, Manager, "manager@example.com");
        return await c.L.Disconnections.ApproveAsync(order.Id, default);
    }

    // ── Rules ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRules_DefaultToZero_AreSaved_AndValidated()
    {
        await using var l = await Location.CreateAsync();
        (await l.Disconnections.GetRulesAsync(default)).Should().Be(new DisconnectionRulesDto(0m, 0m));

        await l.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(200m, 150m), default);
        await l.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(250m, 100m), default);

        (await l.Disconnections.GetRulesAsync(default)).Should().Be(new DisconnectionRulesDto(250m, 100m));
        foreach (var bad in new[] { new DisconnectionRulesDto(-1m, 0m), new DisconnectionRulesDto(0m, 1.005m) })
        {
            var act = () => l.Disconnections.SaveRulesAsync(bad, default);
            await act.Should().ThrowAsync<RuleException>();
        }
    }

    // ── The list ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AConsumerPastADisconnectionDate_IsOnTheList_WithWhatIsOverdue()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        var list = await c.L.Disconnections.GetCandidatesAsync(default);

        list.Should().ContainSingle().Which.Should().Match<CandidateDto>(x =>
            x.Name == "Ana Reyes" && x.OverdueBills == 1 && x.AmountDue == 378m && x.DaysPast == 20 && x.OldestDisconnectionDate == new DateOnly(2026, 11, 28) && x.Balance == 378m);
    }

    [Fact]
    public async Task PartPayment_ReducesTheAmount_FullPaymentTakesTheConsumerOffTheList()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await PayAsync(c, 100m);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Single().AmountDue.Should().Be(278m);

        await PayAsync(c, 278m);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheSmallestAmount_KeepsSmallBalancesOffTheList()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(500m, 0m), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();

        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(378m, 0m), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().ContainSingle();
    }

    [Fact]
    public async Task ABillNotYetPastItsDisconnectionDate_IsNotOnTheList()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var bill = await c.L.Db.Bills.SingleAsync();
        bill.DisconnectionDate = new DateOnly(2026, 12, 18); // today: not past
        await c.L.Db.SaveChangesAsync();

        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
    }

    // ── The order ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ListingAConsumer_MakesAPendingWorkOrder_AndTakesThemOffTheList()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        var orders = await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], "Third notice sent"), default);

        orders.Should().ContainSingle().Which.Should().Match<OrderDto>(o => o.OrderNumber == "WO-000001" && o.Status == "Pending" && o.AmountDue == 378m && o.IsMine && o.Notes == "Third notice sent");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
        var again = () => c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*not overdue any more, or is already on an order*");
        var none = () => c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([], null), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("Choose at least one consumer.");
    }

    [Fact]
    public async Task NoOneApprovesTheirOwnList_AndRejectingNeedsAReason()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();

        var own = () => c.L.Disconnections.ApproveAsync(order.Id, default);
        await own.Should().ThrowAsync<RuleException>().WithMessage("*listed yourself*");
        Become(c.L, Manager, "manager@example.com");
        var silent = () => c.L.Disconnections.RejectAsync(order.Id, new DecisionRequest(" "), default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
        var rejected = await c.L.Disconnections.RejectAsync(order.Id, new DecisionRequest("Promised to pay Friday"), default);

        (rejected.Status, rejected.DecisionReason).Should().Be(("Rejected", "Promised to pay Friday"));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().ContainSingle("a rejected order puts the consumer back on the list");
    }

    [Fact]
    public async Task OnlyTheLister_CanCancelAnOrder_BeforeItIsCarriedOut()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        Become(c.L, Manager, "manager@example.com");
        var stranger = () => c.L.Disconnections.CancelAsync(order.Id, default);
        await stranger.Should().ThrowAsync<RuleException>().WithMessage("Only the person who listed*");

        Become(c.L, Lister, "cashier@example.com");
        (await c.L.Disconnections.CancelAsync(order.Id, default)).Status.Should().Be("Cancelled");
    }

    // ── Cutting the service ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApprovedOrder_Carried_Out_MakesTheConsumerDisconnected_AndNotBilled()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        var early = () => c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("Ask for the reconnection first*");

        var done = await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, 142.5m), default);

        (done.Status, done.DisconnectedOn, done.FinalReading, done.DisconnectedBy).Should().Be(("Disconnected", new DateOnly(2026, 12, 18), 142.5m, "manager@example.com"));
        (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).State.Should().Be("Disconnected");
        (await c.L.Db.Consumers.CountAsync(x => x.ConsumerState == ConsumerStatus.Active)).Should().Be(0, "a disconnected consumer is not in a bill run");
    }

    [Fact]
    public async Task APendingOrder_CannotBeCarriedOut_AndAPaidConsumerIsNotCut()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        var pending = () => c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);
        await pending.Should().ThrowAsync<RuleException>().WithMessage("Only an approved order*");

        Become(c.L, Manager, "manager@example.com");
        await c.L.Disconnections.ApproveAsync(order.Id, default);
        Become(c.L, Lister, "cashier@example.com");
        await PayAsync(c, 378m); // pays between the approval and the crew's visit
        var cut = () => c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);
        await cut.Should().ThrowAsync<RuleException>().WithMessage("*has paid what was overdue*");
        (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).State.Should().Be("Active");
    }

    // ── Reconnection ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Reconnection_ChargesItsFee_AndNeedsEverythingPaid()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0m, 150m), default);
        var order = await ApprovedAsync(c);
        await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);

        var asked = await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);

        (asked.Status, asked.ReconnectionFee, asked.Balance).Should().Be(("Reconnecting", 150m, 528m));
        (await c.L.Db.LedgerEntries.SingleAsync(e => e.Kind == LedgerEntryKind.Fee)).Should().Match<LedgerEntry>(e => e.Debit == 150m && e.Reference == "WO-000001" && e.Description == "Reconnection fee");

        Become(c.L, Lister, "cashier@example.com");
        await PayAsync(c, 500m);
        var short_ = () => c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);
        await short_.Should().ThrowAsync<RuleException>().WithMessage("*28.00 is still unpaid*");

        await PayAsync(c, 28m);
        var done = await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);
        (done.Status, done.ReconnectedOn, done.Balance).Should().Be(("Reconnected", new DateOnly(2026, 12, 18), 0m));
        (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).State.Should().Be("Active");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task WithNoReconnectionFee_NothingIsCharged_AndOnlyADisconnectedConsumerCanAsk()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        var notYet = () => c.L.Disconnections.RequestReconnectionAsync(order.Id, default);
        await notYet.Should().ThrowAsync<RuleException>().WithMessage("Only a disconnected consumer*");
        await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);

        var asked = await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);

        (asked.ReconnectionFee, await c.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Fee)).Should().Be((0m, 0));
    }

    [Fact]
    public async Task AReconnectedConsumer_CanBeListedAgainLater()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);
        await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);
        await PayAsync(c, 378m);
        await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);

        // The old bill is paid now, so nothing is overdue; a new overdue bill would list them again.
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
        (await c.L.Disconnections.SearchAsync(new OrderQuery(Status: "Open"), default)).Total.Should().Be(0);
        (await c.L.Disconnections.SearchAsync(new OrderQuery(Status: "Reconnected"), default)).Total.Should().Be(1);
    }

    // ── Search and isolation ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheOrders_AreSearchable_AndAnotherLocationSeesNothing()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var c = await SetUpAsync(a);
        var order = (await a.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();

        (await a.Disconnections.SearchAsync(new OrderQuery(Search: "Reyes", Status: "Pending"), default)).Total.Should().Be(1);
        (await a.Disconnections.SearchAsync(new OrderQuery(Search: "WO-000001"), default)).Total.Should().Be(1);
        (await b.Disconnections.SearchAsync(new OrderQuery(), default)).Total.Should().Be(0);
        (await b.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
        var read = () => b.Disconnections.GetAsync(order.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ANumberSeriesAddedLater_IsCreatedTheFirstTimeItIsNeeded()
    {
        await using var l = await Location.CreateAsync();
        l.Db.NumberSeries.RemoveRange(await l.Db.NumberSeries.Where(s => s.Code == NumberSeriesCodes.WorkOrder).ToListAsync());
        await l.Db.SaveChangesAsync();

        var number = await l.Numbers.NextAsync(NumberSeriesCodes.WorkOrder, default);
        await l.Db.SaveChangesAsync();

        number.Should().Be("WO-000001");
        var unknown = () => l.Numbers.NextAsync("nonsense", default);
        await unknown.Should().ThrowAsync<RuleException>().WithMessage("*not set up*");
    }
}
