using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Disconnections;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Maintenance;

/// <summary>
/// Work from December 18, 2026. Ana's leak: done in 2 hours with 91.00 of pipe and 200.00 of labor, sent back once, charged 250.00. The same leak again
/// three days later, still open and late. A pump's scheduled care, done. An emergency that skipped approval. Two calls, one of them about the first leak.
/// </summary>
public class MaintenanceReportTests
{
    private static readonly ReportQuery Dates = new(From: new DateOnly(2026, 12, 1), To: new DateOnly(2026, 12, 31));
    private static object? At(ReportResult r, IReadOnlyList<object?> row, string column) => row[r.Columns.ToList().IndexOf(column)];

    private static async Task<DisconnectionTests.Ctx> BusyAsync(Location? existing = null)
    {
        var c = await DisconnectionTests.SetUpAsync(existing);
        var l = c.L;
        var leak = await JobOrderTests.TypeAsync(l);
        var crew = await l.Lists.SaveCrewAsync(null, new CrewRequest("Crew A", null, true, []), default);
        var pipe = await l.Lists.SaveMaterialAsync(null, new MaterialRequest("PIPE", "PVC pipe", null, "m", 45.50m), default);
        var call = await l.Requests.ReportAsync(new ReportProblemRequest(leak, RequestSource.Phone, "Leak", null, ConsumerId: c.Ana.Id), default);
        await l.Requests.ReportAsync(new ReportProblemRequest(leak, RequestSource.WalkIn, "Leak", "Ben", Address: "Market"), default);

        var ask = (await JobOrderTests.AskAsync(l, consumerId: c.Ana.Id)) with { CrewId = crew.Id, IsChargeable = true, RequestIds = [call.Id], Lines = [new JobLineRequest(null, JobLineKind.Material, pipe.Id, null, null, null, null, 3m), new JobLineRequest(null, JobLineKind.Labor, null, null, "Tony", null, 100m, 2m)] };
        var job = await l.Jobs.CreateAsync(ask, default);
        JobOrderTests.Become(l, JobOrderTests.Tech, "tech@example.com");
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        await l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest(job.Lines.Select(x => new JobLineRequest(x.Id, x.Kind, x.MaterialId, null, x.Description, x.Unit, null, x.Planned, 2m)).ToList()), default);
        l.Time.Advance(TimeSpan.FromHours(2));
        await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "New coupling", 4m), default);
        JobOrderTests.Become(l, JobOrderTests.Boss, "boss@example.com");
        await l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(false, "Still wet"), default);
        JobOrderTests.Become(l, JobOrderTests.Tech, "tech@example.com");
        await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "New coupling", 4m), default);
        JobOrderTests.Become(l, JobOrderTests.Boss, "boss@example.com");
        await l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(true, null), default);
        await l.Jobs.ChargeAsync(job.Job.Id, new ChargeRequest(250m, null), default);

        var pump = await l.Assets.SaveAsync(null, new AssetRequest("P-1", "Pump 1", AssetKind.Pump, AssetCondition.Good, c.Route.ZoneId, "Pump house"), default);
        await l.Plans.SaveAsync(null, new MaintenancePlanRequest("Oil the pump", null, await JobOrderTests.TypeAsync(l, "PUMP"), pump.Id, null, null, 1, IntervalUnit.Weeks, false, new DateOnly(2026, 12, 18), 0, ["Oil"]), default);
        await l.Plans.RunDueAsync(default);
        var care = (await l.Jobs.SearchAsync(new JobOrderQuery(Kind: JobOrderKind.Preventive), default)).Items.Single();
        foreach (var t in (await l.Jobs.StartAsync(care.Id, new StepRequest(), default)).Tasks) await l.Jobs.SetTaskAsync(care.Id, t.Id, true, default);
        await l.Jobs.FinishAsync(care.Id, new FinishRequest(null, "Oiled"), default);

        var emergency = await l.Jobs.CreateAsync(await JobOrderTests.AskAsync(l, "MAINLEAK", MaintenancePriority.Emergency, 20000m), default);
        var hours = l.Time.GetUtcNow();
        await l.Interruptions.SaveAsync(null, new InterruptionRequest(InterruptionKind.Emergency, "Main leak", [c.Route.ZoneId], hours.AddHours(-1), hours.AddHours(3), JobOrderId: emergency.Job.Id, ConsumersAffected: 10), default);
        l.Time.Advance(TimeSpan.FromDays(3));
        await l.Jobs.CreateAsync((await JobOrderTests.AskAsync(l, consumerId: c.Ana.Id)) with { ReportedAt = l.Time.GetUtcNow() }, default);
        l.Time.Advance(TimeSpan.FromDays(5));
        return c;
    }

    private static ReportService Reports(Location l) => new(l.Uow, l.Time);

    [Fact]
    public async Task TheReports_CountTheWork()
    {
        var c = await BusyAsync();
        await using var l = c.L;
        async Task<ReportResult> Run(string key) => await Reports(l).RunAsync(key, Dates, default);

        var register = await Run("job-register");
        register.Rows.Select(r => At(register, r, "Job no.")).Should().Equal("JO-000001", "JO-000002", "JO-000003", "JO-000004");
        (At(register, register.Totals!, "Actual cost"), At(register, register.Totals!, "Hours of work")).Should().Be((291m, 2m));

        var costs = await Run("job-costs");
        var first = costs.Rows[0];
        (At(costs, first, "Materials"), At(costs, first, "Labor"), At(costs, first, "Estimate"), At(costs, first, "Over or under")).Should().Be((91m, 200m, 336.50m, -45.50m));
        var used = await Run("materials-used");
        (At(used, used.Rows.Single(), "Planned"), At(used, used.Rows.Single(), "Used"), At(used, used.Rows.Single(), "Cost")).Should().Be((3m, 2m, 91m));

        var repeats = await Run("repeat-repairs");
        (At(repeats, repeats.Rows.Single(), "Job no."), At(repeats, repeats.Rows.Single(), "Earlier job"), At(repeats, repeats.Rows.Single(), "Days between")).Should().Be(("JO-000004", "JO-000001", 3));
        (await Run("rework")).Rows.Should().ContainSingle().Which[6].Should().Be("Still wet");
        (await Run("unapproved-emergencies")).Rows.Should().ContainSingle().Which[0].Should().Be("JO-000003");
        var late = await Run("late-jobs");
        late.Rows.Select(r => r[0]).Should().Equal("JO-000003", "JO-000004");

        var leaks = await Run("leaks");
        (At(leaks, leaks.Totals!, "Leaks"), At(leaks, leaks.Totals!, "Water lost (m³)"), At(leaks, leaks.Totals!, "Repaired")).Should().Be((3, 4m, 1));
        var charges = await Run("repair-charges");
        (At(charges, charges.Rows.Single(), "Charged"), At(charges, charges.Rows.Single(), "Unpaid")).Should().Be((250m, 250m));
        var care = await Run("preventive");
        care.Rows.Select(r => At(care, r, "Result")).Should().Equal("Done on time", "Late");
        var off = await Run("interruptions");
        (At(off, off.Rows.Single(), "Hours"), At(off, off.Rows.Single(), "Consumer-hours")).Should().Be((193m, 1930m));
        var requests = await Run("request-register");
        requests.Rows.Select(r => At(requests, r, "Status")).Should().Equal("Resolved", "Open");
        var people = await Run("crew-performance");
        (At(people, people.Totals!, "Jobs finished"), At(people, people.Totals!, "Sent back"), At(people, people.Totals!, "Cost")).Should().Be((2, 1, 291m));
        var deadlines = await Run("deadlines");
        (At(deadlines, deadlines.Totals!, "Finished on time"), At(deadlines, deadlines.Totals!, "Finished late"), At(deadlines, deadlines.Totals!, "% finished on time")).Should().Be((2, 2, 50m));
        (await Run("turnaround")).Rows[^1][1].Should().Be(2);
        (await Run("causes")).Rows.Should().ContainSingle().Which[0].Should().Be("Worn part");
    }

    [Fact]
    public async Task EveryFigure_OpensJobsThatAddUpToIt()
    {
        var c = await BusyAsync();
        await using var l = c.L;
        var service = Reports(l);
        var keys = service.Catalog.Where(i => i.Group == "Maintenance").Select(i => i.Key).ToList();
        keys.Should().HaveCount(21);
        var (counts, seen) = (new[] { "Jobs", "Jobs finished", "Repairs", "Leaks", "Open", "For approval", "On hold", "To check", "Started on time", "Started late", "Finished on time", "Finished late", "Still in time", "On time", "Late", "Failures", "Scheduled care", "Emergencies", "0 to 2 days", "3 to 7 days", "8 to 30 days", "Over 30 days" }, new HashSet<string>());
        foreach (var key in keys)
        {
            var r = await service.RunAsync(key, Dates, default);
            (r.Key, r.Title).Should().Be((key, service.Catalog.Single(i => i.Key == key).Title));
            r.Rows.Should().NotBeEmpty(key).And.OnlyContain(x => x.Count == r.Columns.Count, key);
            r.Totals?.Should().HaveCount(r.Columns.Count, key);
            r.Links.Should().HaveCount(r.Rows.Count, key);
            foreach (var (row, links) in r.Rows.Zip(r.Links!))
                foreach (var (column, link) in links)
                {
                    column.Should().BeLessThan(r.Columns.Count, key);
                    if (row[column] is null or "" or 0 or 0m) continue;
                    seen.Add(link.Kind);
                    if (link.Kind == "job") l.Db.JobOrders.Any(j => j.Id == link.Id).Should().BeTrue(key);
                    if (link.Kind == "request") l.Db.ServiceRequests.Any(j => j.Id == link.Id).Should().BeTrue(key);
                    if (link.Kind == "asset") l.Db.Assets.Any(j => j.Id == link.Id).Should().BeTrue(key);
                    if (link.Kind != "report") continue;
                    var opened = await service.RunAsync(link.Report!, link.Query!, default);
                    if (counts.Contains(r.Columns[column])) opened.Rows.Should().HaveCount((int)row[column]!, $"{key}: {r.Columns[column]} of {row[0]}");
                    else if (r.Columns[column].StartsWith("Cost")) At(opened, opened.Totals!, "Actual cost").Should().Be(row[column], $"{key}: {r.Columns[column]} of {row[0]}");
                }
        }
        seen.Should().BeEquivalentTo("job", "request", "asset", "consumer", "report");
    }

    [Fact]
    public async Task TheAnalyticsPage_CountsTheSameWork_AndOpensIt()
    {
        var c = await BusyAsync();
        await using var l = c.L;
        var service = new AnalyticsService(l.Uow, new AgingService(l.Uow, l.Time), l.Time);
        var year = new AnalyticsQuery(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));
        var page = await service.GetAsync(AnalyticsArea.Maintenance, year, default);
        decimal? Kpi(string key) => page.Kpis.Single(k => k.Key == key).Value;
        (Kpi("requests"), Kpi("jobs"), Kpi("finished"), Kpi("ontime"), Kpi("cost"), Kpi("lost"), Kpi("open"), Kpi("late")).Should().Be((2m, 4m, 2m, 100m, 291m, 4m, 3m, 2m));
        foreach (var figure in page.Kpis.Select(k => k.Key).Except(["ontime", "hours", "cost", "lost"]))
            (await service.RecordsAsync(AnalyticsArea.Maintenance, year, new AnalyticsDrill(figure), default)).Total.Should().Be((int)Kpi(figure)!, figure);
        foreach (var s in page.SeriesDefinitions) await service.RecordsAsync(AnalyticsArea.Maintenance, year, new AnalyticsDrill(s.Key, Month: "2026-12"), default);
        foreach (var b in page.Breakdowns)
            foreach (var row in b.Rows)
                (await service.RecordsAsync(AnalyticsArea.Maintenance, year, new AnalyticsDrill(b.Key, row.Key), default)).Total.Should().Be((int)row.Values[b.Columns[0].Key], $"{b.Key} {row.Label}");
        var other = await service.GetAsync(AnalyticsArea.Maintenance, year with { ZoneId = Guid.NewGuid() }, default);
        other.Kpis.Single(k => k.Key == "jobs").Value.Should().Be(0m);
    }

    /// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
    [Fact]
    public async Task TheFlowAndItsReports_Run_OnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("99999999-0000-0000-0000-00000000000a"));
        await BusyAsync(l);
        foreach (var info in Reports(l).Catalog.Where(i => i.Group == "Maintenance")) (await Reports(l).RunAsync(info.Key, Dates, default)).Rows.Should().NotBeEmpty(info.Key);
        (await l.Jobs.SearchAsync(new JobOrderQuery(Status: "Open", Late: true, Mine: true), default)).Total.Should().BeGreaterThanOrEqualTo(0);
        (await l.Requests.SimilarAsync(new SimilarQuery(Latitude: 10m, Longitude: 123m), default)).Should().BeEmpty();
    }
}
