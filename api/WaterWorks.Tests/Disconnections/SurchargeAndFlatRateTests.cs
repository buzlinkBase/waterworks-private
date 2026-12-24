using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class SurchargeAndFlatRateTests
{
    private static async Task<DisconnectionTests.Ctx> NewMonthAsync()
    {
        // Ana's November bill is posted; use December for a fresh run.
        var c = await DisconnectionTests.SetUpAsync();
        return c;
    }

    [Fact]
    public async Task ASurcharge_IsAddedToTheBill_AndPostsWithIt()
    {
        var l = await Location.CreateAsync();
        await using var _ = l;
        var service = new SurchargeService(l.Uow);
        var created = await service.SaveAsync(null, new SurchargeRequest("Garbage fee", 25m, null, true), default);
        var again = () => service.SaveAsync(null, new SurchargeRequest("Garbage fee", 10m, null, true), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already a surcharge*");
        var zero = () => service.SaveAsync(null, new SurchargeRequest("Free", 0m, null, true), default);
        await zero.Should().ThrowAsync<RuleException>();

        var book = await SurchargeBook.LoadAsync(l.Db, default);
        var residential = (await l.ResidentialAsync()).Id;
        book.For(residential).Should().ContainSingle(s => s.Name == "Garbage fee" && s.Amount == 25m);

        await service.SaveAsync(created.Id, new SurchargeRequest("Garbage fee", 25m, null, false), default);
        (await SurchargeBook.LoadAsync(l.Db, default)).For(residential).Should().BeEmpty("an inactive surcharge is not billed");
    }

    [Fact]
    public void TheCalculator_AddsSurchargeLines_ToTheChargesOfTheBill()
    {
        var input = new BillInput(0, RateMethod.WholeUsageBracket, [], 100m, null, null, 150m, [new SurchargeInput("Garbage fee", 25m)]);
        var bill = BillCalculator.Compute(input);
        bill.Lines.Select(x => (x.Kind, x.Amount)).Should().Equal((BillLineKind.Water, 150m), (BillLineKind.Surcharge, 25m), (BillLineKind.PreviousBalance, 100m));
        (bill.CurrentCharges, bill.TotalDue).Should().Be((175m, 275m));
    }

    [Fact]
    public async Task AFlatRateConsumer_IsBilledWithoutAMeterOrReading_AndPostsToTheLedger()
    {
        var c = await NewMonthAsync();
        await using var _ = c.L;
        await new SurchargeService(c.L.Uow).SaveAsync(null, new SurchargeRequest("Garbage fee", 20m, null, true), default);

        var flat = await c.L.AddConsumerAsync("Pedro Unmetered", c.Route);
        await c.L.Consumers.UpdateAsync(flat.Id, new ConsumerRequest(flat.AccountNo, flat.Name, flat.Address, null, null, null, flat.ClassificationId, flat.RouteId, null, null, null, null, false, 150m), default);

        var period = await c.L.Db.BillingPeriods.SingleAsync();
        // Ana's bill is posted already; the run makes only the draft of the flat consumer.
        var run = await c.L.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);
        var bill = await c.L.Db.Bills.Include(b => b.Lines).SingleAsync(b => b.ConsumerId == flat.Id);
        (bill.ReadingId, bill.RateSetId, bill.Consumption).Should().Be((null, null, 0m));
        bill.CurrentCharges.Should().Be(170m, "the flat rate and the garbage fee");
        bill.Lines.Select(x => x.Description).Should().Contain(["Flat rate", "Garbage fee"]);

        await c.L.BillRuns.PostAsync(run.Id, default);
        (await c.L.Db.LedgerEntries.Where(e => e.ConsumerId == flat.Id).SumAsync(e => e.Debit - e.Credit)).Should().Be(170m);
    }

    [Fact]
    public async Task TheFlatRate_MustBeAPositiveMoneyAmount()
    {
        var c = await NewMonthAsync();
        await using var _ = c.L;
        var bad = () => c.L.Consumers.UpdateAsync(c.Ana.Id, new ConsumerRequest(c.Ana.AccountNo, c.Ana.Name, c.Ana.Address, null, null, null, c.Ana.ClassificationId, c.Ana.RouteId, null, null, null, null, false, -5m), default);
        await bad.Should().ThrowAsync<RuleException>().WithMessage("*flat rate must be more than 0*");
    }
}
