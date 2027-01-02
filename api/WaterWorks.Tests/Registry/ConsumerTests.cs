using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

public class ConsumerTests
{
    private static ConsumerQuery All => new();

    [Fact]
    public async Task ANewConsumer_GetsTheNextAccountNumber_AndTheNextSequenceOnItsRoute()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();

        var first = await l.AddConsumerAsync("Ana", route);
        var second = await l.AddConsumerAsync("Ben", route);

        first.AccountNo.Should().Be("000001");
        second.AccountNo.Should().Be("000002");
        (first.Sequence, second.Sequence).Should().Be((10, 20));
        first.BarangayName.Should().Be("Poblacion");
        first.ZoneName.Should().Be("Zone 1");
        first.State.Should().Be("Active");
    }

    [Fact]
    public async Task AnEmail_IsChecked_ButAnOldBadOneDoesNotStopOtherChanges()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana", route);
        ConsumerRequest With(string? email, string name = "Ana") => new(ana.AccountNo, name, null, null, email, null, ana.ClassificationId, route.Id, null, null, null, null);

        (await l.Consumers.UpdateAsync(ana.Id, With(" ana.cruz+water@mail.example.com "), default)).Email.Should().Be("ana.cruz+water@mail.example.com");
        foreach (var bad in new[] { "ana", "ana@example", "ana@example.com, ben@example.com", "@example.com" })
        {
            var save = () => l.Consumers.UpdateAsync(ana.Id, With(bad), default);
            await save.Should().ThrowAsync<RuleException>().WithMessage("*not valid*");
        }
        (await l.Consumers.UpdateAsync(ana.Id, With(null), default)).Email.Should().BeNull();

        (await l.Db.Consumers.SingleAsync(c => c.Id == ana.Id)).Email = "none";
        await l.Db.SaveChangesAsync();
        (await l.Consumers.UpdateAsync(ana.Id, With("none", "Ana Cruz"), default)).Name.Should().Be("Ana Cruz");
    }

    [Fact]
    public async Task ATypedAccountNumber_IsKept_AndMustBeUnique()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();

        var created = await l.AddConsumerAsync("Ana", route, "OLD-0042");
        created.AccountNo.Should().Be("OLD-0042");

        var duplicate = () => l.AddConsumerAsync("Ben", route, "old-0042".ToUpperInvariant());
        await duplicate.Should().ThrowAsync<RuleException>().WithMessage("*already used*");
    }

    [Fact]
    public async Task AConsumer_NeedsAName_ARoute_AndAnActiveClassification()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var classification = await l.ResidentialAsync();

        var noName = () => l.Consumers.CreateAsync(new ConsumerRequest(null, " ", null, null, null, null, classification.Id, route.Id, null, null, null, null), default);
        var noRoute = () => l.Consumers.CreateAsync(new ConsumerRequest(null, "Ana", null, null, null, null, classification.Id, Guid.NewGuid(), null, null, null, null), default);
        var badLatitude = () => l.Consumers.CreateAsync(new ConsumerRequest(null, "Ana", null, null, null, null, classification.Id, route.Id, null, 95, null, null), default);

        await noName.Should().ThrowAsync<RuleException>().WithMessage("Name is required.");
        await noRoute.Should().ThrowAsync<RuleException>().WithMessage("Choose the route.");
        await badLatitude.Should().ThrowAsync<RuleException>().WithMessage("*Latitude*");
    }

    [Fact]
    public async Task MovingAConsumerToAnotherRoute_FollowsItsZoneAndBarangay()
    {
        await using var l = await Location.CreateAsync();
        var a = await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");
        var b = await l.AddRouteAsync("San Jose", "Zone 9", "Route Z");
        var consumer = await l.AddConsumerAsync("Ana", a);

        var moved = await l.Consumers.UpdateAsync(consumer.Id, new ConsumerRequest(consumer.AccountNo, "Ana", "Purok 1", null, null, null, consumer.ClassificationId, b.Id, null, null, null, null), default);

        (moved.BarangayName, moved.ZoneName, moved.RouteName).Should().Be(("San Jose", "Zone 9", "Route Z"));
        moved.Sequence.Should().Be(10);
    }

    [Fact]
    public async Task Search_FindsByNameAccountAddressAndMeter_AndFiltersByPlace()
    {
        await using var l = await Location.CreateAsync();
        var a = await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");
        var b = await l.AddRouteAsync("San Jose", "Zone 9", "Route Z");
        var ana = await l.AddConsumerAsync("ana reyes", a);
        await l.AddConsumerAsync("ben cruz", b);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-100", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 10), default);

        (await l.Consumers.SearchAsync(All with { Search = "reyes" }, false, default)).Items.Select(x => x.Name).Should().Equal("ana reyes");
        (await l.Consumers.SearchAsync(All with { Search = ana.AccountNo }, false, default)).Total.Should().Be(1);
        (await l.Consumers.SearchAsync(All with { Search = "M-100" }, false, default)).Items.Single().Name.Should().Be("ana reyes");
        (await l.Consumers.SearchAsync(All with { RouteId = b.Id }, false, default)).Items.Single().Name.Should().Be("ben cruz");
        (await l.Consumers.SearchAsync(All with { BarangayId = a.BarangayId }, false, default)).Total.Should().Be(1);
        (await l.Consumers.SearchAsync(All, false, default)).Total.Should().Be(2);
    }

    [Fact]
    public async Task TheList_IsPaged_InRouteOrder()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        for (var i = 1; i <= 5; i++) await l.AddConsumerAsync($"Consumer {i}", route);

        var page2 = await l.Consumers.SearchAsync(All with { Page = 2, PageSize = 2 }, false, default);

        page2.Total.Should().Be(5);
        page2.Items.Select(x => x.Name).Should().Equal("Consumer 3", "Consumer 4");
    }

    [Fact]
    public async Task TheBalance_IsTheLedgerSum_AndHiddenWhenTheCallerMayNotSeeIt()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var consumer = await l.AddConsumerAsync("Ana", route);

        var withDebt = await l.Consumers.AddOpeningBalanceAsync(consumer.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 350.50m, null), default);
        withDebt.Balance.Should().Be(350.50m);
        withDebt.HasOpeningBalance.Should().BeTrue();
        (await l.Consumers.LedgerAsync(consumer.Id, new LedgerQuery(), default)).Items.Single().Should().Match<LedgerLine>(x => x.Kind == "Opening" && x.Debit == 350.50m && x.Description == "Opening balance");

        l.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = consumer.Id, EntryDate = new DateOnly(2026, 11, 30), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 50m });
        await l.Db.SaveChangesAsync();
        var afterCredit = await l.Consumers.GetAsync(consumer.Id, includeBalance: true, default);
        afterCredit.Balance.Should().Be(300.50m);

        (await l.Consumers.SearchAsync(All, includeBalance: true, default)).Items.Single().Balance.Should().Be(300.50m);
        (await l.Consumers.SearchAsync(All, includeBalance: false, default)).Items.Single().Balance.Should().BeNull();
        var hidden = await l.Consumers.GetAsync(consumer.Id, includeBalance: false, default);
        (hidden.Balance, hidden.HasOpeningBalance).Should().Be((null, null));
    }

    [Fact]
    public async Task TheLedger_IsNarrowedByDateTypeAndWords_AndPaged()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var (ana, ben) = (await l.AddConsumerAsync("Ana", route), await l.AddConsumerAsync("Ben", route));
        LedgerEntry Entry(Guid who, int day, LedgerEntryKind kind, string description, string? reference = null) =>
            new() { ConsumerId = who, EntryDate = new DateOnly(2026, 12, day), Kind = kind, Description = description, Reference = reference, Debit = 10m };
        l.Db.LedgerEntries.AddRange(
            Entry(ana.Id, 1, LedgerEntryKind.Bill, "Water bill November", "B-1"), Entry(ana.Id, 5, LedgerEntryKind.Payment, "Payment", "OR-7"),
            Entry(ana.Id, 9, LedgerEntryKind.Bill, "Water bill December", "B-2"), Entry(ben.Id, 5, LedgerEntryKind.Bill, "Water bill November", "B-3"));
        await l.Db.SaveChangesAsync();
        async Task<IEnumerable<string?>> Found(LedgerQuery q) => (await l.Consumers.LedgerAsync(ana.Id, q, default)).Items.Select(x => x.Reference);

        (await Found(new LedgerQuery())).Should().Equal("B-2", "OR-7", "B-1");
        (await Found(new LedgerQuery(Kind: LedgerEntryKind.Bill))).Should().Equal("B-2", "B-1");
        (await Found(new LedgerQuery(From: new DateOnly(2026, 12, 1), To: new DateOnly(2026, 12, 5)))).Should().Equal("OR-7", "B-1");
        (await Found(new LedgerQuery(Search: "December"))).Should().Equal("B-2");
        (await Found(new LedgerQuery(Search: "OR-7"))).Should().Equal("OR-7");
        var second = await l.Consumers.LedgerAsync(ana.Id, new LedgerQuery(Page: 2, PageSize: 2), default);
        (second.Total, second.Items.Single().Reference).Should().Be((3, "B-1"));
        await l.Consumers.Invoking(c => c.LedgerAsync(Guid.NewGuid(), new LedgerQuery(), default)).Should().ThrowAsync<WaterWorks.Core.Common.NotFoundException>();
    }

    [Fact]
    public async Task AnOpeningBalance_CannotBeZeroOrHaveFractionsOfACentavo()
    {
        await using var l = await Location.CreateAsync();
        var consumer = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());

        var zero = () => l.Consumers.AddOpeningBalanceAsync(consumer.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 0, null), default);
        var fraction = () => l.Consumers.AddOpeningBalanceAsync(consumer.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 10.005m, null), default);

        await zero.Should().ThrowAsync<RuleException>();
        await fraction.Should().ThrowAsync<RuleException>().WithMessage("*two decimals*");
    }

    [Fact]
    public async Task AnOpeningBalance_IsEnteredOnce()
    {
        await using var l = await Location.CreateAsync();
        var consumer = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        await l.Consumers.AddOpeningBalanceAsync(consumer.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 100m, null), default);

        var again = () => l.Consumers.AddOpeningBalanceAsync(consumer.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 100m, null), default);

        await again.Should().ThrowAsync<RuleException>().WithMessage("*already has an opening balance*");
        (await l.Db.LedgerEntries.CountAsync()).Should().Be(1);
    }

    private static async Task<ConsumerRequest> NewRequestAsync(Location l, OpeningEntryRequest? opening, string? accountNo = null)
    {
        var route = await l.AddRouteAsync();
        return new ConsumerRequest(accountNo, "Ana", null, null, null, null, (await l.ResidentialAsync()).Id, route.Id, null, null, null, null, Opening: opening);
    }

    [Fact]
    public async Task ANewConsumer_CanBringTheirMeterLastReadingAndBalance()
    {
        await using var l = await Location.CreateAsync();
        var opening = new OpeningEntryRequest("M-1", null, "1/2", 125.5m, new DateOnly(2026, 11, 28), 350.50m, new DateOnly(2026, 11, 30));

        var ana = await l.Consumers.CreateAsync(await NewRequestAsync(l, opening), default);

        ana.Balance.Should().Be(350.50m);
        (await l.Consumers.LedgerAsync(ana.Id, new LedgerQuery(), default)).Items.Single().Kind.Should().Be("Opening");
        ana.Meters.Single().Should().Match<MeterHistoryItem>(m => m.MeterNo == "M-1" && m.InitialReading == 125.5m && m.FromDate == new DateOnly(2026, 11, 28) && m.ToDate == null);
    }

    [Fact]
    public async Task ABadBeginningEntry_SavesNothing()
    {
        await using var l = await Location.CreateAsync();

        var noMeter = async () => await l.Consumers.CreateAsync(await NewRequestAsync(l, new OpeningEntryRequest(null, null, null, 10m, null, null, null)), default);
        var noDate = async () => await l.Consumers.CreateAsync(await NewRequestAsync(l, new OpeningEntryRequest(null, null, null, null, null, 10m, null)), default);

        await noMeter.Should().ThrowAsync<RuleException>().WithMessage("Enter the meter number*");
        await noDate.Should().ThrowAsync<RuleException>().WithMessage("*date the balance*");
        l.Db.ChangeTracker.Clear();
        (await l.Db.Consumers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AutomaticNumbering_StepsOverNumbersAlreadyTaken()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Typed", route, "000001");

        (await l.AddConsumerAsync("Auto", route)).AccountNo.Should().Be("000002");
    }

    [Fact]
    public async Task AConsumerOfAnotherLocation_IsNotFound()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var consumer = await a.AddConsumerAsync("Ana", await a.AddRouteAsync());

        var read = () => b.Consumers.GetAsync(consumer.Id, true, default);

        await read.Should().ThrowAsync<NotFoundException>();
        (await b.Consumers.SearchAsync(All, true, default)).Total.Should().Be(0);
    }
}
