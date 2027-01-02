using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Import;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Core.Registry;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Import;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set (see <see cref="MySqlTestDatabase"/>); otherwise it does nothing.</summary>
public class MySqlSmokeTests
{
    private static ConsumerImportRow Row(int n, string name, string? meter = null, string? balance = null) =>
        new(n, null, name, "Purok 1", null, null, null, "residential", "Poblacion", "Zone 1", "Route A", null, null, null, null,
            meter, "Itron", meter is null ? null : "1/2", meter is null ? null : "12.5", null, balance, null);

    [Fact]
    public async Task SetupImportSearchAndIsolation_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var a = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");
        var b = Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b");
        await using var one = await Location.CreateAsync(database, a);
        await using var two = await Location.CreateAsync(database, b);

        var request = new ConsumerImportRequest("mysql-1", "f.xlsx", true, false, new DateOnly(2026, 11, 30),
            [Row(2, "Ana Reyes", "M-1", "1,250.50"), Row(3, "Ben Cruz", "M-2", "-20"), Row(4, "Cora")]);
        var result = await one.Import.CommitAsync(request, default);
        var repeated = await one.Import.CommitAsync(request, default);

        (result.Imported, result.MetersCreated, result.OpeningBalanceTotal).Should().Be((3, 2, 1230.50m));
        repeated.Repeated.Should().BeTrue();

        var list = await one.Consumers.SearchAsync(new ConsumerQuery(Search: "reyes"), includeBalance: true, default);
        list.Items.Single().Should().Match<ConsumerListItem>(c => c.Name == "Ana Reyes" && c.Balance == 1250.50m && c.MeterNo == "M-1");
        (await one.Consumers.SearchAsync(new ConsumerQuery(Search: "M-2"), false, default)).Items.Single().Name.Should().Be("Ben Cruz");
        (await one.Db.Consumers.CountAsync()).Should().Be(3);
        (await two.Db.Consumers.CountAsync()).Should().Be(0, "the other location sees nothing");

        var routes = await one.Structure.GetRoutesAsync(null, default);
        routes.Single().ConsumerCount.Should().Be(3);
    }

    [Fact]
    public async Task RatesPeriodsAndReadings_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("cccccccc-0000-0000-0000-00000000000c"));
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 0m), default);
        var residential = (await l.ResidentialAsync()).Id;

        var rateSet = await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.Progressive, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        (await l.Rates.ResolveAsync(ana.Id, new DateOnly(2026, 12, 1), default)).RateSetId.Should().Be(rateSet.Id);
        (await l.Rates.CalculateAsync(rateSet.Id, new CalculationRequest(residential, null, 21m), default)).Total.Should().Be(348m);

        var months = new List<Guid>();
        foreach (var (y, m, reading) in new[] { (2026, 9, 10m), (2026, 10, 20m), (2026, 11, 30m), (2026, 12, 80m) })
        {
            var period = await l.Periods.CreateAsync(y, m, default);
            var outcome = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(ana.Id, reading, null, null, null, null)]), default)).Single();
            outcome.Error.Should().BeNull();
            if (y == 2026 && m < 12) await l.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
            months.Add(period.Id);
        }

        var december = (await l.Readings.SearchAsync(new ReadingQuery(PeriodId: months[3], FlaggedOnly: true), default)).Items.Single();
        december.PreviousReading.Should().Be(30m);
        december.Consumption.Should().Be(50m);
        december.Flags.Should().Equal("HighConsumption"); // average 10, 50 is far above
        (await l.Readings.GetSheetAsync(months[3], route.Id, default)).Rows.Single().AverageConsumption.Should().Be(10m);
        (await l.Readings.FindAsync(months[3], "0", default)).Rows.Should().NotBeEmpty();
        (await l.Periods.ListAsync(default)).Should().HaveCount(4);
    }

    [Fact]
    public async Task ADiscountWithAWaivedCharge_AndACorrectedLastReading_LoadOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000009"));
        async Task Load(string kind, Dictionary<string, string?> row) => await l.Masters.CommitAsync(kind, new MasterImportRequest(kind, "file.xlsx", false, [new(2, row)]), default);
        await Load(ImportKinds.Surcharges, new() { ["Name"] = "Garbage fee", ["Amount"] = "50" });
        await Load(ImportKinds.Discounts, new() { ["Name"] = "Lifeline", ["Amount"] = "10", ["Waived charges"] = "Garbage fee" });
        (await l.Db.DiscountTypes.Include(d => d.Waivers).SingleAsync(d => d.Name == "Lifeline")).Waivers.Should().ContainSingle();

        await l.AddConsumerAsync("Ana", await l.AddRouteAsync(), "A-1");
        await Load(ImportKinds.ConsumerDiscounts, new() { ["Account no."] = "a-1", ["Discount"] = "Lifeline" });
        await Load(ImportKinds.ConsumerInstallments, new() { ["Account no."] = "A-1", ["What it is for"] = "Connection fee", ["Amount per bill"] = "250", ["Bills left"] = "4" });
        await Load(ImportKinds.ConsumerDeposits, new() { ["Account no."] = "A-1", ["Amount"] = "500", ["Date received"] = "2020-05-04" });
        var deposits = new WaterWorks.Core.Deposits.DepositService(l.Uow, l.Time);
        (await deposits.GetAsync(default)).TotalHeld.Should().Be(500);
        await deposits.RemoveAsync((await deposits.GetAsync(default)).Rows.Single().Id, default);
        (await deposits.GetAsync(default)).Rows.Should().BeEmpty();
        (await l.Discounts.SearchAsync(new(), default)).Items.Single().Status.Should().Be("Approved");
        (await l.Db.ConsumerCharges.AsNoTracking().SingleAsync()).Bills.Should().Be(4);
        ConsumerImportRequest Reading(string key, string reading) => new(key, "m.xlsx", false, false, null,
            [new ConsumerImportRow(2, "A-1", null, null, null, null, null, null, null, null, null, null, null, null, null, "M-1", null, null, reading, null, null, null)], ConsumerImportMode.Meters);
        await l.Import.CommitAsync(Reading("m1", "100"), default);
        await l.Import.CommitAsync(Reading("m2", "150"), default);
        (await l.Db.MeterAssignments.AsNoTracking().SingleAsync()).InitialReading.Should().Be(150);
    }
}
