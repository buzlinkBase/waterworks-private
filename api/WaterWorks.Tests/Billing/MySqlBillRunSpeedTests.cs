using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Rates;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;
using Xunit.Abstractions;

namespace WaterWorks.Tests.Billing;

/// <summary>
/// How long a bill run takes on a real MySQL with a realistic number of consumers. Runs only when
/// WATERWORKS_TEST_MYSQL is set. The data is written straight to the tables (the point is the run, not the entry).
/// </summary>
public class MySqlBillRunSpeedTests(ITestOutputHelper output)
{
    private const int Consumers = 3000;

    [Fact]
    public async Task ARunOfThousandsOfConsumers_GeneratesAndPostsInReasonableTime()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("eeeeeeee-0000-0000-0000-00000000000e"));
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.Progressive, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, 20m, 18m, 0m), new RateTierRequest(residential, null, null, 25m, 0m)]), default);
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, new Core.Periods.ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);

        var routeEntity = await l.Db.Routes.Include(r => r.Zone).SingleAsync();
        var random = new Random(7);
        for (var i = 1; i <= Consumers; i++)
        {
            var consumer = new Consumer
            {
                Id = Guid.CreateVersion7(), AccountNo = $"S{i:000000}", Name = $"Consumer {i}", ClassificationId = residential,
                RouteId = routeEntity.Id, ZoneId = routeEntity.ZoneId, BarangayId = routeEntity.Zone.BarangayId, Sequence = i,
            };
            var meter = new Meter { Id = Guid.CreateVersion7(), MeterNo = $"SM{i:000000}", Size = "1/2", MeterState = MeterStatus.Installed };
            var assignment = new MeterAssignment { Id = Guid.CreateVersion7(), ConsumerId = consumer.Id, MeterId = meter.Id, FromDate = new DateOnly(2026, 1, 1), InitialReading = 100m };
            var use = random.Next(0, 45);
            l.Db.AddRange(consumer, meter, assignment, new Reading
            {
                ConsumerId = consumer.Id, BillingPeriodId = period.Id, MeterAssignmentId = assignment.Id, PreviousReading = 100m, CurrentReading = 100m + use,
                Consumption = use, ReadingState = ReadingStatus.Approved, ReadOn = new DateOnly(2026, 12, 3),
            });
            if (i % 500 == 0) await l.Db.SaveChangesAsync();
        }
        await l.Db.SaveChangesAsync();
        l.Db.ChangeTracker.Clear();

        var clock = Stopwatch.StartNew();
        var request = new GenerateRequest(period.Id, BillRunScope.Location, null);
        var run = await l.BillRuns.GenerateAsync(request, default);
        var generate = clock.Elapsed; clock.Restart();
        l.Db.ChangeTracker.Clear();
        var again = await l.BillRuns.GenerateAsync(request, default);
        var regenerate = clock.Elapsed; clock.Restart();
        l.Db.ChangeTracker.Clear();
        var posted = await l.BillRuns.PostAsync(again.Id, default);
        var post = clock.Elapsed;

        output.WriteLine($"{Consumers} consumers: generate {generate.TotalSeconds:0.0}s, generate again {regenerate.TotalSeconds:0.0}s, post {post.TotalSeconds:0.0}s");
        (run.Drafts, again.Drafts, posted.Posted).Should().Be((Consumers, Consumers, Consumers));
        (generate + regenerate + post).Should().BeLessThan(TimeSpan.FromMinutes(5));
    }
}
