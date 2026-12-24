using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

/// <summary>E-VAT is on every consumer's bill, except a consumer marked exempt.</summary>
public class VatTests
{
    private static async Task<(Location L, BillingPeriod Period)> SetUpAsync()
    {
        var l = await Location.CreateAsync(vat: true);
        var route = await l.AddRouteAsync();
        foreach (var name in new[] { "Ana", "Ben" })
        {
            var id = (await l.AddConsumerAsync(name, route)).Id;
            (await l.Db.Consumers.SingleAsync(c => c.Id == id)).FlatRateAmount = 403m;
        }
        await l.Db.SaveChangesAsync();
        var december = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(december.Id, new(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        return (l, await l.Db.BillingPeriods.SingleAsync());
    }

    private static async Task<Dictionary<string, decimal>> ChargesAsync(Location l, Guid runId) =>
        (await l.BillRuns.GetBillsAsync(runId, new BillQuery(), default)).Items.ToDictionary(b => b.ConsumerName, b => b.CurrentCharges);

    // ── What a bill looks like ─────────────────────────────────────────────────────────────────────

    private static readonly DiscountInput Senior = new("Senior citizen", DiscountMethod.Percent, 5m, 30m, null, CanStack: false);
    private static readonly DiscountInput Pwd = Senior with { Name = "PWD" };
    private static readonly DiscountInput Promo = new("Promo", DiscountMethod.Percent, 10m, null, null);

    /// <summary>20 m³ is 403.00 of water, 35 m³ is 700.00.</summary>
    private static BillComputation Bill(decimal consumption, params DiscountInput[] discounts) =>
        BillCalculator.Compute(new BillInput(consumption, RateMethod.WholeUsageBracket, [new TariffTier(20, consumption == 20 ? 20.15m : 20m, 0m), new TariffTier(null, 20m, 0m)], 0m, discounts,
            Surcharges: [new SurchargeInput("E-VAT", 12m, SurchargeMethod.Percent, Base: ChargeBase.NetWater)]));

    private static decimal[] Amounts(BillComputation bill) => bill.Lines.Select(x => x.Amount).ToArray();

    [Fact]
    public void ARegularConsumer_PaysVatOnTheWater() => Amounts(Bill(20)).Should().Equal(403m, 48.36m);

    [Fact]
    public void ASenior_PaysVatOnTheDiscountedWater()
    {
        Amounts(Bill(20, Senior)).Should().Equal(403m, -20.15m, 45.94m);
        Bill(20, Senior).CurrentCharges.Should().Be(428.79m);
    }

    [Fact]
    public void ASeniorOverTheLimit_IsBilledLikeAnyone() => Amounts(Bill(35, Senior)).Should().Equal(700m, 84m);

    [Fact]
    public void ASeniorWithABiggerPromo_GetsThePromoAlone_WhateverTheOrder()
    {
        foreach (var bill in new[] { Bill(20, Senior, Promo), Bill(20, Promo, Senior) })
        {
            Amounts(bill).Should().Equal(403m, -40.30m, 43.52m);
            bill.CurrentCharges.Should().Be(406.22m);
        }
        var small = Promo with { Value = 2m };
        Bill(20, small, Senior).CurrentCharges.Should().Be(428.79m, "the senior discount saves more");
        Bill(35, Senior, small).CurrentCharges.Should().Be(768.32m, "over the limit the senior discount is out, and the promo stays");
    }

    [Fact]
    public void SeniorAndPwdTogether_GiveOnlyOne_TheFirstOnATie()
    {
        Bill(20, Senior, Pwd).Lines.Single(x => x.Kind == BillLineKind.Discount).Description.Should().Be("Senior citizen (5%)");
        Bill(20, Pwd, Senior).Lines.Single(x => x.Kind == BillLineKind.Discount).Description.Should().Be("PWD (5%)");
    }

    [Fact]
    public void DiscountsThatCombine_AreAddedUp_AndWinOverOneThatDoesNot_WhenTogetherTheySaveMore()
    {
        var (a, b) = (Promo with { Name = "A", Value = 3m }, Promo with { Name = "B", Value = 4m });
        Bill(20, a, Senior, b).Lines.Where(x => x.Kind == BillLineKind.Discount).Select(x => x.Description).Should().Equal("A (3%)", "B (4%)");
    }

    // ── Through the location's setup and a bill run ────────────────────────────────────────────────

    [Fact]
    public async Task AnApprovedSenior_IsBilledWithVatOnTheDiscountedCharge()
    {
        var (l, period) = await SetUpAsync();
        await using var _ = l;
        var type = await l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, null, 12, true, CanStack: false), default);
        var ana = await l.Db.Consumers.SingleAsync(c => c.Name == "Ana");
        var e = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, [], null), default);
        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30)), default);

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);

        (await ChargesAsync(l, run.Id)).Should().Equal(new Dictionary<string, decimal> { ["Ana"] = 428.79m, ["Ben"] = 451.36m });
        (await l.BillRuns.PostAsync(run.Id, default)).Posted.Should().Be(2);
    }

    [Fact]
    public async Task ADiscountCannotWaiveVat()
    {
        await using var l = await Location.CreateAsync(vat: true);
        var vat = await l.Db.Surcharges.SingleAsync();
        var waive = () => l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, null, 12, true, WaivedSurchargeIds: [vat.Id]), default);
        await waive.Should().ThrowAsync<RuleException>().WithMessage("A discount can't waive E-VAT*");
    }

    [Fact]
    public async Task EveryConsumerIsChargedVat_ExceptOneMarkedExempt()
    {
        var (l, period) = await SetUpAsync();
        await using var _ = l;
        var whole = new GenerateRequest(period.Id, BillRunScope.Location, null);
        var run = await l.BillRuns.GenerateAsync(whole, default);
        (await ChargesAsync(l, run.Id)).Should().Equal(new Dictionary<string, decimal> { ["Ana"] = 451.36m, ["Ben"] = 451.36m });
        (await l.Db.BillLines.CountAsync(x => x.Description == "E-VAT (12%)" && x.Amount == 48.36m)).Should().Be(2);

        (await l.Db.Consumers.SingleAsync(c => c.Name == "Ana")).VatExempt = true;
        await l.Db.SaveChangesAsync();

        var stale = () => l.BillRuns.PostAsync(run.Id, default);
        await stale.Should().ThrowAsync<RuleException>().WithMessage("1 bill is out of date*");
        await l.BillRuns.GenerateAsync(whole, default);
        (await ChargesAsync(l, run.Id)).Should().Equal(new Dictionary<string, decimal> { ["Ana"] = 403m, ["Ben"] = 451.36m });
        var ana = (await l.BillRuns.GetRunBillDetailsAsync(run.Id, default)).Single(b => b.ConsumerName == "Ana");
        ana.Lines.Select(x => (x.Description, x.Amount)).Should().Equal(("Flat rate", 403m), ("E-VAT (exempt)", 0m));
        (await l.BillRuns.PostAsync(run.Id, default)).Posted.Should().Be(2);
        (await l.Consumers.GetAsync(ana.ConsumerId, true, default)).Balance.Should().Be(403m);
    }

    [Fact]
    public async Task Vat_CanChangeItsRate_ButIsNeverLimitedToAClassification()
    {
        await using var l = await Location.CreateAsync(vat: true);
        var sut = new SurchargeService(l.Uow);
        var vat = (await sut.ListAsync(default)).Single();
        (vat.IsVat, vat.IsActive, vat.Amount, vat.Base, vat.ClassificationId).Should().Be((true, true, 12m, ChargeBase.NetWater, null));

        var limited = () => sut.SaveAsync(vat.Id, new SurchargeRequest("E-VAT", 12m, l.Db.Classifications.First().Id, true, SurchargeMethod.Percent), default);
        await limited.Should().ThrowAsync<RuleException>().WithMessage("*mark that consumer VAT exempt*");
        (await sut.SaveAsync(vat.Id, new SurchargeRequest("E-VAT", 10m, null, true, SurchargeMethod.Percent), default)).Should().Match<SurchargeDto>(s => s.IsVat && s.Amount == 10m);
        (await sut.CloneAsync(vat.Id, default)).IsVat.Should().BeFalse("a location has one VAT");
    }
}
