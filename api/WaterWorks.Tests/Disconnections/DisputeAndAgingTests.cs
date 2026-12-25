using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disputes;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class DisputeAndAgingTests
{
    private static DisputeService Disputes(Location l) => new(l.Uow, l.User, l.Time);
    private static async Task<Guid> BillAsync(Location l) => (await Disputes(l).SearchBillsAsync("B-00000001", default)).Single().Id;

    [Fact]
    public async Task ADisputedBill_IsHeldFromDisconnection_UntilItIsClosed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        (await service.GetRulesAsync(default)).Should().Be(new DisputeRulesDto(true, true), "both holds are on unless the location turns them off");

        var bill = await BillAsync(c.L);
        var d = await service.RaiseAsync(new RaiseDisputeRequest(bill, "Meter was read wrong"), default);
        d.Status.Should().Be("Open");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();

        var again = () => service.RaiseAsync(new RaiseDisputeRequest(bill, "Again"), default);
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
        await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task ADisputeNeedsAPostedBill_AndAReason()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var none = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest(Guid.NewGuid(), "x"), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("Choose the bill.");
        var bill = await BillAsync(c.L);
        var blank = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest(bill, " "), default);
        await blank.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task TheBillToDispute_IsFoundByNumberAccountOrName_AndMarkedWhileDisputed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        foreach (var term in new[] { "0001", c.Ana.AccountNo, c.Ana.Name[1..], $" {c.Ana.AccountNo} ", "", null })
            (await service.SearchBillsAsync(term, default)).Should().Contain(b => b.BillNumber == "B-00000001" && b.ConsumerName == c.Ana.Name && !b.Disputed, $"searched '{term}'");
        (await service.SearchBillsAsync("nobody", default)).Should().BeEmpty();

        var d = await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        (await service.SearchBillsAsync("B-00000001", default)).Single().Disputed.Should().BeTrue();
        await service.CloseAsync(d.Id, new CloseDisputeRequest("Confirmed", false), default);
        (await service.SearchBillsAsync("B-00000001", default)).Single().Disputed.Should().BeFalse();

        var bill = await c.L.Db.Bills.SingleAsync(b => b.BillNumber == "B-00000001");
        bill.BillState = BillStatus.Draft;
        await c.L.Db.SaveChangesAsync();
        (await service.SearchBillsAsync("", default)).Should().NotContain(b => b.Id == bill.Id, "a draft can still be made again");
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
