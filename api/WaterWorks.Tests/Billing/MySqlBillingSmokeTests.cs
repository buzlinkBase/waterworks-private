using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set (see <see cref="MySqlTestDatabase"/>); otherwise it does nothing.</summary>
public class MySqlBillingSmokeTests
{
    [Fact]
    public async Task GenerateRegeneratePostAndRelease_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("dddddddd-0000-0000-0000-00000000000d"));
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        var consumers = new List<ConsumerDetail>();
        foreach (var (name, meterNo) in new[] { ("Ana", "M-1"), ("Ben", "M-2"), ("Cora", "M-3") })
        {
            var c = await l.AddConsumerAsync(name, route);
            var meter = await l.Meters.SaveAsync(null, new MeterRequest(meterNo, null, "1/2", null), default);
            await l.Meters.AssignAsync(c.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 100m), default);
            consumers.Add(c);
        }
        var rate = await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        await l.Consumers.AddOpeningBalanceAsync(consumers[0].Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 100m, null), default);

        foreach (var (c, reading) in consumers.Zip(new[] { 121m, 105m, 112m }))
        {
            var outcome = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(c.Id, reading, null, null, null, null)]), default)).Single();
            outcome.Error.Should().BeNull();
            await l.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        }

        var request = new GenerateRequest(period.Id, BillRunScope.Location, null);
        var first = await l.BillRuns.GenerateAsync(request, default);
        (first.Drafts, first.TotalCharges, first.TotalDue).Should().Be((3, 378m + 150m + 216m, 378m + 150m + 216m + 100m));

        // Regenerating after a rate change replaces the drafts in place (a real delete and insert on MySQL).
        await l.Rates.SaveAsync(rate.Id, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 20m, 0m)]), default);
        var second = await l.BillRuns.GenerateAsync(request, default);
        (second.Id, second.Drafts, second.TotalCharges).Should().Be((first.Id, 3, 420m + 150m + 240m));
        (await l.Db.Bills.CountAsync()).Should().Be(3);
        (await l.Db.BillLines.CountAsync()).Should().Be(3 + 1, "three water lines and Ana's previous balance line");

        var posted = await l.BillRuns.PostAsync(first.Id, default);
        (posted.Posted, posted.TotalDue).Should().Be((3, 420m + 150m + 240m + 100m));
        (await l.BillRuns.GetBillsAsync(first.Id, new BillQuery(), default)).Items.Select(b => b.BillNumber).Should().Equal("B-00000001", "B-00000002", "B-00000003");
        (await l.Consumers.GetAsync(consumers[0].Id, true, default)).Balance.Should().Be(520m);
        (await l.BillRuns.ReleaseAsync(first.Id, default)).Released.Should().Be(3);
        (await l.BillRuns.GetUsageAsync(default)).Single().BillsIssued.Should().Be(3);
        var board = (await l.BillRuns.GetBoardAsync(period.Id, default)).Single();
        (board.Consumers, board.Approved, board.Released).Should().Be((3, 3, 3));
        (await l.Rates.GetAsync(rate.Id, default)).IsLocked.Should().BeTrue();
    }
}
