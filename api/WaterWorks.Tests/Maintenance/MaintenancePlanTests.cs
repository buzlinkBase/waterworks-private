using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Maintenance;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Maintenance;

/// <summary>Today is 2026-12-18.</summary>
public class MaintenancePlanTests
{
    private static async Task<(Location L, AssetDto Pump, MaintenancePlanDto Plan)> SetUpAsync(DateOnly next, bool fromCompletion = false, int lead = 3)
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var pump = await l.Assets.SaveAsync(null, new AssetRequest("P-1", "Pump 1", AssetKind.Pump, AssetCondition.Good, route.ZoneId, "Pump house"), default);
        var plan = await l.Plans.SaveAsync(null, new MaintenancePlanRequest("Oil the pump", null, await JobOrderTests.TypeAsync(l, "PUMP"), pump.Id, null, null, 1, IntervalUnit.Months, fromCompletion, next, lead, ["Oil", "Listen"], 500m), default);
        return (l, pump, plan);
    }

    [Fact]
    public async Task AJobIsMade_TheLeadDaysAhead_Once_AndNeedsNoApproval()
    {
        var (l, _, plan) = await SetUpAsync(new DateOnly(2026, 12, 22));
        await using var __ = l;
        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { ApprovalFrom = 0m }, default);
        (await l.Plans.RunDueAsync(default)).Should().Be(0);
        l.Time.Advance(TimeSpan.FromDays(1));
        (await l.Plans.RunDueAsync(default)).Should().Be(1);
        (await l.Plans.RunDueAsync(default)).Should().Be(0);

        var job = (await l.Jobs.SearchAsync(new JobOrderQuery(), default)).Items.Single();
        (job.Kind, job.Status, job.PlanDueOn, job.EstimatedCost, job.AssetName, job.RequestedBy).Should().Be((JobOrderKind.Preventive, JobOrderStatus.Ready, new DateOnly(2026, 12, 22), 500m, "Pump 1", MaintenancePlanService.MadeBy));
        job.RepairDueAt.Should().Be(new DateTime(2026, 12, 22, 16, 0, 0), "the end of the day in the Philippines");
        (await l.Jobs.GetAsync(job.Id, default)).Tasks.Select(t => t.Description).Should().Equal("Oil", "Listen");
        (await l.Plans.ListAsync(default)).Single().Should().Match<MaintenancePlanDto>(p => p.NextDueOn == new DateOnly(2027, 1, 22) && p.OpenJobNumber == job.JobNumber);
    }

    [Fact]
    public async Task ANeglectedSchedule_LeavesOneJob_AndCountsTheDatesPassedOver()
    {
        var (l, _, _) = await SetUpAsync(new DateOnly(2026, 9, 1));
        await using var __ = l;
        (await l.Plans.RunDueAsync(default)).Should().Be(1);
        var job = await l.Db.JobOrders.AsNoTracking().SingleAsync();
        (job.PlanDueOn, job.PlanSkipped).Should().Be((new DateOnly(2026, 12, 1), 3));
        l.Time.Advance(TimeSpan.FromDays(60));
        (await l.Plans.RunDueAsync(default)).Should().Be(0, "the last one is still open");
    }

    [Fact]
    public async Task CountedFromCompletion_TheNextIsAMonthAfterTheWork()
    {
        var (l, pump, _) = await SetUpAsync(new DateOnly(2026, 12, 18), fromCompletion: true);
        await using var __ = l;
        await l.Plans.RunDueAsync(default);
        var id = (await l.Db.JobOrders.AsNoTracking().SingleAsync()).Id;
        l.Time.Advance(TimeSpan.FromDays(10));
        var job = await l.Jobs.StartAsync(id, new StepRequest(), default);
        foreach (var t in job.Tasks) await l.Jobs.SetTaskAsync(id, t.Id, true, default);
        await l.Jobs.FinishAsync(id, new FinishRequest(null, "Oiled", AssetCondition: AssetCondition.Fair), default);
        JobOrderTests.Become(l, JobOrderTests.Boss, "boss@example.com");
        await l.Jobs.VerifyAsync(id, new VerifyRequest(true, null), default);
        (await l.Plans.ListAsync(default)).Single().NextDueOn.Should().Be(new DateOnly(2027, 1, 28));
        (await l.Assets.GetAsync(pump.Id, default)).Should().Match<AssetDto>(a => a.Condition == AssetCondition.Fair && a.Jobs == 1 && a.Failures == 0);
    }

    [Fact]
    public async Task ASchedule_IsChecked()
    {
        var (l, pump, _) = await SetUpAsync(new DateOnly(2026, 12, 22));
        await using var __ = l;
        var good = new MaintenancePlanRequest("Other", null, await JobOrderTests.TypeAsync(l, "PUMP"), pump.Id, null, null, 1, IntervalUnit.Weeks, false, new DateOnly(2027, 1, 1), 3, null);
        foreach (var bad in new[] { good with { Name = "Oil the pump" }, good with { Every = 0 }, good with { LeadDays = 7 }, good with { AssetId = null }, good with { EstimatedCost = -1m }, good with { ZoneId = Guid.NewGuid() } })
            await ((Func<Task>)(() => l.Plans.SaveAsync(null, bad, default))).Should().ThrowAsync<RuleException>();
        await l.Plans.SaveAsync(null, good, default);
    }

    [Fact]
    public async Task AnInterruption_CountsItsConsumers_AndTheHoursUntilTheWaterIsBack()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana", route);
        await l.AddConsumerAsync("Ben", await l.AddRouteAsync("San Roque", "Zone 9", "Route Z"));
        foreach (var c in l.Db.Consumers) c.ConsumerState = ConsumerStatus.Active;
        await l.Db.SaveChangesAsync();
        var start = l.Time.GetUtcNow();
        var ask = new InterruptionRequest(InterruptionKind.Planned, "Main repair", [route.ZoneId], start.AddHours(2), start.AddHours(6));
        await ((Func<Task>)(() => l.Interruptions.SaveAsync(null, ask with { ExpectedEndAt = start }, default))).Should().ThrowAsync<RuleException>();
        await ((Func<Task>)(() => l.Interruptions.SaveAsync(null, ask with { ZoneIds = [] }, default))).Should().ThrowAsync<RuleException>();

        var i = await l.Interruptions.SaveAsync(null, ask, default);
        (i.InterruptionNumber, i.Status, i.ConsumersAffected, i.Hours).Should().Be(("WI-000001", InterruptionStatus.Scheduled, 1, null));
        InterruptionPdf.Render(i, new DateOnly(2026, 12, 18), new BillDocumentOptions("Town", null, null)).Should().NotBeEmpty();
        l.Time.Advance(TimeSpan.FromHours(3));
        (await l.Interruptions.SearchAsync(new InterruptionQuery("Ongoing"), default)).Items.Single().Hours.Should().Be(1m);
        l.Time.Advance(TimeSpan.FromHours(4));
        (await l.Interruptions.RestoreAsync(i.Id, new StepRequest(), default)).Should().Match<InterruptionDto>(x => x.Status == InterruptionStatus.Restored && x.Hours == 5m && x.IsLate);
        await ((Func<Task>)(() => l.Interruptions.CancelAsync(i.Id, new DecisionRequest("x"), default))).Should().ThrowAsync<RuleException>();
    }
}
