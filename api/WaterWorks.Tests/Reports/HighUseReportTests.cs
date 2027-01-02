using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Reports;

/// <summary>Everyone here usually uses 10 m³ a month. Months run from August to December 2026.</summary>
public class HighUseReportTests
{
    private static async Task<(Location L, Dictionary<int, Guid> Periods, RouteDto A, RouteDto B)> SetUpAsync(Location? existing = null)
    {
        var l = existing ?? await Location.CreateAsync();
        var periods = new Dictionary<int, Guid>();
        for (var m = 8; m <= 12; m++) periods[m] = (await l.Periods.CreateAsync(2026, m, default)).Id;
        return (l, periods, await l.AddRouteAsync(), await l.AddRouteAsync(route: "Route B"));
    }

    /// <summary>Reads the consumer's meter from August on. Null: nobody read it that month.</summary>
    private static async Task<Guid> AddAsync(Location l, Dictionary<int, Guid> periods, RouteDto route, string name, params decimal?[] uses)
    {
        var id = (await l.AddConsumerAsync(name, route)).Id;
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-" + name, null, "1/2", null), default);
        await l.Meters.AssignAsync(id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 0m), default);
        var total = 0m;
        for (var i = 0; i < uses.Length; i++)
        {
            if (uses[i] is not { } use) continue;
            total += use;
            var o = (await l.Readings.CaptureAsync(new CaptureRequest(periods[8 + i], [new CaptureEntry(id, total, null, null, null, null)]), default)).Single();
            o.Error.Should().BeNull();
            if (i < 4) await l.Readings.ApproveAsync([o.ReadingId!.Value], default);   // December still waits for review
        }
        return id;
    }

    private static async Task<(string Subtitle, List<string> Rows)> RunAsync(Location l, Guid period, Guid? route = null)
    {
        var r = await new ReportService(l.Uow, l.Time).RunAsync("high-use", new ReportQuery(period, RouteId: route), default);
        string Cell(IReadOnlyList<object?> row, string column) => FormattableString.Invariant($"{row[r.Columns.ToList().IndexOf(column)]:0.#}");
        return (r.Subtitle, r.Rows.Select(row => string.Join(" | ", new[] { "Consumer", "Usual use (m³)", "Use (m³)", "Months covered", "Increase (%)", "High in a row", "Check" }.Select(c => Cell(row, c)))).ToList());
    }

    private static async Task CheckAsync(Location? existing = null)
    {
        var (l, periods, a, b) = await SetUpAsync(existing);
        await using var _ = l;
        await AddAsync(l, periods, a, "Leaking", 10, 10, 10, 30, 30);
        await AddAsync(l, periods, b, "Once", 10, 10, 10, 10, 25);
        await AddAsync(l, periods, a, "Over", 10, 10, 10, 30, 10);
        await AddAsync(l, periods, a, "Missed", 10, 10, 10, null, 22);     // 11 a month
        await AddAsync(l, periods, a, "Small", 2, 2, 2, 2, 8);             // four times as much, but under 10 m³
        await AddAsync(l, periods, a, "New", null, null, null, null, 50);  // nothing to compare with
        var cut = await AddAsync(l, periods, a, "WasCut", 10, 10, 10, null, 28);
        l.Db.DisconnectionOrders.Add(new DisconnectionOrder
        {
            Id = Guid.NewGuid(), OrderNumber = "WO-1", ConsumerId = cut, Reason = "Unpaid", RequestedBy = "Staff", OrderState = DisconnectionStatus.Reconnected,
            DisconnectedOn = new DateOnly(2026, 11, 1), ReconnectedOn = new DateOnly(2026, 11, 30),
        });
        await l.Db.SaveChangesAsync();

        // The leak raised its own average, so the reading itself passes in its second month.
        l.Db.Readings.Single(r => r.Consumer.Name == "Leaking" && r.BillingPeriodId == periods[12]).Flags.Should().Be(ReadingFlags.None);
        var december = await RunAsync(l, periods[12]);
        december.Subtitle.Should().Be("December 2026 · 3 consumers, 1 possible leak");
        december.Rows.Should().Equal("Leaking | 10 | 30 | 1 | 200 | 2 | Possible leak", "WasCut | 10 | 28 | 1 | 180 | 1 | High use", "Once | 10 | 25 | 1 | 150 | 1 | High use");

        var november = await RunAsync(l, periods[11]);
        november.Rows.Should().BeEquivalentTo("Leaking | 10 | 30 | 1 | 200 | 1 | High use", "Over | 10 | 30 | 1 | 200 | 1 | High use");
        var routeB = await RunAsync(l, periods[12], b.Id);
        (routeB.Subtitle, routeB.Rows.Count).Should().Be(("December 2026 · 1 consumer, 0 possible leaks · Route B", 1));
    }

    [Fact]
    public Task TwoHighReadingsInARow_ArePossibleLeak_AndMissedMonthsAreSpread() => CheckAsync();

    /// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
    [Fact]
    public async Task ItAlsoRuns_OnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await CheckAsync(await Location.CreateAsync(database, Guid.Parse("99999999-0000-0000-0000-000000000021")));
    }
}
