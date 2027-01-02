using System.Net;
using System.Net.Http.Json;
using WaterWorks.Core.Common;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Production;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Api;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.Maintenance;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Production;

/// <summary>Ana's December 2026 bill is for 21 m³, water 378.00, in Zone 1 of Poblacion. Today is December 18, 2026.</summary>
public class ProductionTests
{
    private static ProductionService Service(Location l) => new(l.Uow, l.User, l.Time);
    private static Task<WaterSourceDto> AddAsync(Location l, string name, WaterSourceKind kind = WaterSourceKind.Source, Guid? zone = null) =>
        Service(l).SaveSourceAsync(null, new WaterSourceRequest(name, kind, zone, null), default);
    private static ProductionRequest Volume(decimal volume) => new(null, null, volume, null, null);
    private static Task<ReportResult> RunAsync(Location l, string key, Guid period) => new ReportService(l.Uow, l.Time).RunAsync(key, new ReportQuery(period), default);
    private static object? At(ReportResult r, IReadOnlyList<object?> row, string column) => row[r.Columns.ToList().IndexOf(column)];

    [Fact]
    public async Task TheVolume_IsTheDifferenceOfTheReadings_AndNextMonthStartsFromTheLast()
    {
        await using var l = await Location.CreateAsync();
        var well = await AddAsync(l, "Well 1");
        var (november, december) = (await l.Periods.CreateAsync(2026, 11, default), await l.Periods.CreateAsync(2026, 12, default));

        var row = (await Service(l).RecordAsync(november.Id, well.Id, new ProductionRequest(1000m, 1250.5m, null, null, null), default)).Rows.Single();
        (row.Volume, row.RecordedBy).Should().Be((250.5m, "cashier@example.com"));
        var next = (await Service(l).GetSheetAsync(december.Id, default)).Rows.Single();
        (next.SuggestedPrevious, next.Volume).Should().Be((1250.5m, null));

        // A replaced meter: the volume is given, and the new meter's reading starts the month after.
        var replaced = (await Service(l).RecordAsync(december.Id, well.Id, new ProductionRequest(1250.5m, 30m, 300m, null, null), default)).Rows.Single();
        (replaced.PreviousReading, replaced.CurrentReading, replaced.Volume).Should().Be((null, 30m, 300m));

        (await Service(l).ClearAsync(december.Id, well.Id, default)).Rows.Single().Volume.Should().BeNull();
        (await Service(l).RecordAsync(december.Id, well.Id, Volume(5m), default)).Rows.Single().Volume.Should().Be(5m, "a cleared month can be entered again");
    }

    [Fact]
    public async Task WrongEntries_AndLockedMonths_AreRefused()
    {
        await using var l = await Location.CreateAsync();
        var well = await AddAsync(l, "Well 1");
        var period = await l.Periods.CreateAsync(2026, 12, default);
        foreach (var (request, says) in new[]
        {
            (new ProductionRequest(100m, 90m, null, null, null), "*below the previous*"),
            (new ProductionRequest(100m, null, null, null, null), "*both readings*"),
            (Volume(-1m), "*0 or more*"),
            (Volume(1.2345m), "*three decimals*"),
            (new ProductionRequest(null, null, 5m, new DateOnly(2026, 12, 19), null), "*future*"),
        })
        {
            var act = () => Service(l).RecordAsync(period.Id, well.Id, request, default);
            await act.Should().ThrowAsync<RuleException>().WithMessage(says);
        }

        await Service(l).RecordAsync(period.Id, well.Id, Volume(10m), default);
        var remove = () => l.Periods.DeleteAsync(period.Id, default);
        await remove.Should().ThrowAsync<RuleException>().WithMessage("*in use*", "water production was recorded in it");
        l.Db.BillingPeriods.Single().IsLocked = true;
        await l.Db.SaveChangesAsync();
        var record = () => Service(l).RecordAsync(period.Id, well.Id, Volume(11m), default);
        await record.Should().ThrowAsync<RuleException>().WithMessage("*locked*");
        var clear = () => Service(l).ClearAsync(period.Id, well.Id, default);
        await clear.Should().ThrowAsync<RuleException>().WithMessage("*locked*");
    }

    [Fact]
    public async Task ASource_KeepsItsKind_OnceMonthsAreRecorded()
    {
        await using var l = await Location.CreateAsync();
        var zone = (await l.AddRouteAsync()).ZoneId;
        var well = await AddAsync(l, "Well 1");
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await Service(l).RecordAsync(period.Id, well.Id, Volume(10m), default);

        var change = () => Service(l).SaveSourceAsync(well.Id, new WaterSourceRequest("Well 1", WaterSourceKind.ZoneMeter, zone, null), default);
        await change.Should().ThrowAsync<RuleException>().WithMessage("*can't change*");
        (await Service(l).SaveSourceAsync(well.Id, new WaterSourceRequest("Old well", WaterSourceKind.Source, null, null, false), default)).Name.Should().Be("Old well");
        var noZone = () => AddAsync(l, "Meter", WaterSourceKind.ZoneMeter);
        await noZone.Should().ThrowAsync<RuleException>().WithMessage("*zone*");
        var twice = () => AddAsync(l, "Old well");
        await twice.Should().ThrowAsync<RuleException>().WithMessage("*already*");
    }

    [Fact]
    public async Task AnotherLocation_SeesNothing_AndCantUseTheSource()
    {
        var database = new TestDatabase();
        await using var mine = await Location.CreateAsync(database);
        await using var other = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002"));
        var well = await AddAsync(mine, "Well 1");
        (await Service(other).GetSourcesAsync(default)).Should().BeEmpty();
        var period = await other.Periods.CreateAsync(2026, 12, default);
        var record = () => Service(other).RecordAsync(period.Id, well.Id, Volume(1m), default);
        await record.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task TheWaterBalance_ComparesEachMeasuredZone_AndAddsUpToTheSources()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        var period = l.Db.BillingPeriods.Single().Id;
        var zone = (await l.AddRouteAsync()).ZoneId;

        var empty = await RunAsync(l, "water-balance", period);
        empty.Subtitle.Should().Contain("no water produced is recorded");
        (At(empty, empty.Totals!, "Water in (m³)"), At(empty, empty.Totals!, "Billed (m³)"), At(empty, empty.Totals!, "Not billed (m³)")).Should().Be(((object?)null, (object?)21m, (object?)null));

        var well = await AddAsync(l, "Well 1");
        await AddAsync(l, "Well 2");
        var meter = await AddAsync(l, "Zone 1 meter", WaterSourceKind.ZoneMeter, zone);
        await Service(l).RecordAsync(period, well.Id, Volume(50m), default);
        var whole = await RunAsync(l, "water-balance", period);
        whole.Subtitle.Should().EndWith("not recorded yet: Well 2, Zone 1 meter");
        whole.Rows.Single().Should().Equal("", "All zones", 50m, 21m, 29m, 58.0m, 0m, 29m, 1, 0);

        // The zone meter measures water the well already gave: it splits the balance and adds nothing to it.
        await Service(l).RecordAsync(period, meter.Id, Volume(30m), default);
        var split = await RunAsync(l, "water-balance", period);
        split.Rows[0].Should().Equal("Poblacion", "Zone 1", 30m, 21m, 9m, 30.0m, 0m, 9m, 1, 0);
        split.Rows[1].Skip(2).Should().Equal(20m, 0m, 20m, 100.0m, 0m, 20m, 0, 0);
        split.Totals!.Skip(2).Should().Equal(50m, 21m, 29m, 58.0m, 0m, 29m, 1, 0);
    }

    [Fact]
    public async Task TheWaterBalance_ShowsWhatTheRepairedLeaksLost_AsPartOfTheLoss()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        var period = l.Db.BillingPeriods.Single().Id;
        var zone = (await l.AddRouteAsync()).ZoneId;
        var well = await AddAsync(l, "Well 1");
        await Service(l).RecordAsync(period, well.Id, Volume(50m), default);

        await JobOrderTests.CloseAsync(l, await JobOrderTests.AskAsync(l, consumerId: c.Ana.Id), new FinishRequest("Worn part", "Fixed", WaterLost: 4m));
        await JobOrderTests.CloseAsync(l, await JobOrderTests.AskAsync(l), new FinishRequest("Worn part", "Fixed", WaterLost: 5m)); // no zone: on the mains
        await JobOrderTests.CloseAsync(l, await JobOrderTests.AskAsync(l), new FinishRequest("Worn part", "Fixed"));
        await l.Jobs.CreateAsync(await JobOrderTests.AskAsync(l), default); // still leaking: nothing is known yet
        var whole = await RunAsync(l, "water-balance", period);
        whole.Rows.Single().Should().Equal("", "All zones", 50m, 21m, 29m, 58.0m, 9m, 20m, 1, 0);
        whole.Subtitle.Should().Contain("1 leak repaired without an estimate");
        var opens = whole.Links!.Single()[6];
        (opens.Report, opens.Query!.Status).Should().Be(("job-register", "Finished"));
        (await new ReportService(l.Uow, l.Time).RunAsync("job-register", opens.Query, default)).Rows.Should().HaveCount(3);

        var meter = await AddAsync(l, "Zone 1 meter", WaterSourceKind.ZoneMeter, zone);
        await Service(l).RecordAsync(period, meter.Id, Volume(30m), default);
        var split = await RunAsync(l, "water-balance", period);
        split.Rows[0].Should().Equal("Poblacion", "Zone 1", 30m, 21m, 9m, 30.0m, 4m, 5m, 1, 0);
        split.Rows[1].Skip(2).Should().Equal(20m, 0m, 20m, 100.0m, 5m, 15m, 0, 0);
        split.Totals!.Skip(2).Should().Equal(50m, 21m, 29m, 58.0m, 9m, 20m, 1, 0);

        // Finished in December, so another month has none of it.
        var january = (await l.Periods.CreateAsync(2027, 1, default)).Id;
        var next = await RunAsync(l, "water-balance", january);
        At(next, next.Totals!, "Lost in repaired leaks (m³)").Should().Be(0m);
    }

    [Fact]
    public async Task TheRegulatorFigures_GiveTheMonth_AndTheYearSoFar()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        var december = l.Db.BillingPeriods.Single().Id;
        var november = (await l.Periods.CreateAsync(2026, 11, default)).Id;
        var well = await AddAsync(l, "Well 1");
        await Service(l).RecordAsync(november, well.Id, Volume(10m), default);
        await Service(l).RecordAsync(december, well.Id, Volume(50m), default);

        var r = await RunAsync(l, "regulator-figures", december);
        r.Subtitle.Should().Contain("not an official form");
        (object?, object?) Figure(string figure, string unit) { var row = r.Rows.Single(x => (string)x[1]! == figure && (string)x[2]! == unit); return (row[3], row[4]); }
        Figure("Connections billed", "count").Should().Be(((object?)1, (object?)null));
        Figure("Water produced", "m³").Should().Be(((object?)50m, (object?)60m));
        Figure("Water billed", "m³").Should().Be(((object?)21m, (object?)21m));
        Figure("Non-revenue water", "% of produced").Should().Be(((object?)58.0m, (object?)65.0m));
        Figure("Total billed", "PHP").Should().Be(((object?)378m, (object?)378m));
        Figure("Average water charge", "PHP per m³").Should().Be(((object?)18m, (object?)18m));
        Figure("Owed by consumers at the end of the month", "PHP").Should().Be(((object?)478m, (object?)null));
    }
}

public class ProductionApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task SourcesAreMasterData_AndMonthsAreReadings()
    {
        var tenant = Guid.NewGuid();
        var body = new { name = "Well 1", kind = "Source", isActive = true };
        (await factory.ClientFor(tenant, "waterworks:Reading:Capture").PostAsJsonAsync("/api/v1/production/sources", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.ClientFor(tenant, "waterworks:Master Data:Create").PostAsJsonAsync("/api/v1/production/sources", body)).StatusCode.Should().Be(HttpStatusCode.OK);

        var url = $"/api/v1/production/periods/{Guid.NewGuid()}";
        (await factory.ClientFor(tenant, "waterworks:Reading:View").PutAsJsonAsync($"{url}/sources/{Guid.NewGuid()}", new { volume = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.ClientFor(tenant, "waterworks:Reading:View").GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var sources = await factory.ClientFor(tenant, "waterworks:Reading:View").GetStringAsync("/api/v1/production/sources");
        sources.Should().Contain("Well 1").And.Contain("\"Source\"", "the page reads the kind as a word");
    }
}
