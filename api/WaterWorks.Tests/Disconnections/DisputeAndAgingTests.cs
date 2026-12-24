using WaterWorks.Core.Aging;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disputes;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class DisputeAndAgingTests
{
    private static DisputeService Disputes(Location l) => new(l.Uow, l.User, l.Time);

    [Fact]
    public async Task ADisputedBill_IsHeldFromDisconnection_UntilItIsClosed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        (await service.GetRulesAsync(default)).Should().Be(new DisputeRulesDto(true, true), "both holds are on unless the location turns them off");

        var d = await service.RaiseAsync(new RaiseDisputeRequest("B-00000001", "Meter was read wrong"), default);
        d.Status.Should().Be("Open");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();

        var again = () => service.RaiseAsync(new RaiseDisputeRequest("B-00000001", "Again"), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already has an open dispute*");

        (await service.CloseAsync(d.Id, new CloseDisputeRequest("Reading confirmed", false), default)).Status.Should().Be("Resolved");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task WhenTheLocationTurnsTheHoldOff_ADisputeDoesNotProtectTheConsumer()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        await service.SaveRulesAsync(new DisputeRulesDto(true, false), default);
        await service.RaiseAsync(new RaiseDisputeRequest("B-00000001", "Too high"), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task ADisputeNeedsAPostedBill_AndAReason()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var none = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest("B-99999999", "x"), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("*no posted bill*");
        var blank = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest("B-00000001", " "), default);
        await blank.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task TheAging_SplitsWhatIsOwedByAge_WithBucketsFromASetting()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var aging = new AgingService(c.L.Uow, c.L.Time);
        var report = await aging.GetAsync(null, default);
        report.Buckets.Should().Equal("0–30 days", "31–60 days", "61–90 days", "Over 90 days");
        report.Total.Should().Be(378m);
        report.Rows.Single().AccountNo.Should().Be(c.Ana.AccountNo);

        await aging.SaveBucketsAsync(new AgingBucketsDto("5, 10"), default);
        var narrow = await aging.GetAsync(null, default);
        narrow.Buckets.Should().Equal("0–5 days", "6–10 days", "Over 10 days");
        narrow.Totals[^1].Should().Be(378m, "the bill is older than 10 days");

        var bad = () => aging.SaveBucketsAsync(new AgingBucketsDto("thirty"), default);
        await bad.Should().ThrowAsync<RuleException>();
    }
}
