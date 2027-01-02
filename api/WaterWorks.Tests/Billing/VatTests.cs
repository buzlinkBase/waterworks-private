using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Charges;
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

    // ── A discount that leaves VAT off ──────────────────────────────────────────────────────────────

    private static BillComputation VatBill(decimal consumption, params DiscountInput[] discounts) =>
        BillCalculator.Compute(new BillInput(consumption, RateMethod.WholeUsageBracket, [new TariffTier(null, 16.67m, 0m)], 0m, discounts,
            Surcharges: [new SurchargeInput("E-VAT", 12m, SurchargeMethod.Percent, Base: ChargeBase.NetWater, IsVat: true), new SurchargeInput("Garbage", 100m)]));

    [Fact]
    public void ADiscountWithoutVat_TakesItOff_OnlyWhileItIsGiven()
    {
        Amounts(VatBill(20, Senior)).Should().Equal([333.40m, 38.01m, -16.67m, 100m], "VAT comes right after the water, and is still taken on the discounted water");
        var bill = VatBill(20, Senior with { ExemptsVat = true });
        Amounts(bill).Should().Equal(333.40m, 0m, -16.67m, 100m);
        bill.Lines[1].Description.Should().Be("E-VAT (exempt)");
        Amounts(VatBill(35, Senior with { ExemptsVat = true })).Should().Equal(583.45m, 70.01m, 100m);
    }

    [Fact]
    public void ADiscountOnWaterAndSurcharges_IsNotTakenFromVat_WhenItLeavesVatOff() =>
        Amounts(VatBill(20, Senior with { ExemptsVat = true, AppliesTo = DiscountBase.WaterAndSurcharges })).Should().Equal(333.40m, 0m, -21.67m, 100m);

    [Fact]
    public void TheBestDiscount_CountsTheVatItLeavesOff()
    {
        Amounts(VatBill(20, Promo, Senior with { ExemptsVat = true })).Should().Equal(333.40m, 0m, -16.67m, 100m);
        Amounts(VatBill(20, Promo, Senior)).Should().Equal(333.40m, 36.01m, -33.34m, 100m);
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

    [Theory]
    [InlineData(true, null, 382.85), InlineData(false, null, 428.79), InlineData(false, true, 382.85), InlineData(true, false, 428.79)]
    public async Task AnEnrollment_FollowsTheDiscountOnVat_UnlessItSaysOtherwise(bool type, bool? enrollment, double charges)
    {
        var (l, period) = await SetUpAsync();
        await using var _ = l;
        var request = new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, null, 12, true, CanStack: false, ExemptsVat: type);
        var saved = await l.Discounts.SaveTypeAsync(null, request, default);
        (saved.ExemptsVat, (await l.Discounts.CloneTypeAsync(saved.Id, default)).ExemptsVat).Should().Be((type, type));
        var ana = await l.Db.Consumers.SingleAsync(c => c.Name == "Ana");
        var e = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, saved.Id, [], null), default);
        e = await l.Discounts.SetDetailsAsync(e.Id, new DetailsRequest(null, null, enrollment), default);
        (e.VatExempt, e.NoVat).Should().Be((enrollment, enrollment ?? type));
        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30)), default);

        var whole = new GenerateRequest(period.Id, BillRunScope.Location, null);
        var run = await l.BillRuns.GenerateAsync(whole, default);
        (await ChargesAsync(l, run.Id)).Should().Equal(new Dictionary<string, decimal> { ["Ana"] = (decimal)charges, ["Ben"] = 451.36m });

        if (enrollment is null)
        {
            await l.Discounts.SaveTypeAsync(saved.Id, request with { ExemptsVat = !type }, default);
            var stale = () => l.BillRuns.PostAsync(run.Id, default);
            await stale.Should().ThrowAsync<RuleException>().WithMessage("1 bill is out of date*");
        }
        await l.Discounts.RevokeAsync(e.Id, new DecisionRequest("Moved away"), default);
        await l.BillRuns.GenerateAsync(whole, default);
        (await ChargesAsync(l, run.Id))["Ana"].Should().Be(451.36m, "VAT comes back with the full charge");
    }

    [Fact]
    public async Task AnEnrollmentThatEnded_DoesNotLeaveVatOff()
    {
        var (l, period) = await SetUpAsync();
        await using var _ = l;
        var ana = await l.Db.Consumers.SingleAsync(c => c.Name == "Ana");
        var type = new DiscountType { Code = "SENIOR", Name = "Senior citizen", Value = 5m, ExemptsVat = true };
        l.Db.DiscountTypes.Add(type);
        l.Db.DiscountEnrollments.Add(new DiscountEnrollment { ConsumerId = ana.Id, DiscountType = type, EnrollmentState = EnrollmentStatus.Approved, ValidFrom = new DateOnly(2025, 1, 1), ValidTo = new DateOnly(2025, 12, 31) });
        await l.Db.SaveChangesAsync();

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);
        (await ChargesAsync(l, run.Id))["Ana"].Should().Be(451.36m);
    }

    [Fact]
    public async Task TryABill_LeavesVatOff_WhenTheDiscountBeingEditedSaysSo()
    {
        await using var l = await Location.CreateAsync(vat: true);
        var residential = (await l.ResidentialAsync()).Id;
        // As on the setup page: 21 m³ at 21.09 is 442.89, and VAT is taken before discounts.
        l.Db.RateSets.Add(new RateSet { Name = "Water", IsActive = true, EffectiveFrom = new DateOnly(2026, 1, 1), Tiers = [new RateTier { ClassificationId = residential, Rate = 21.09m }] });
        var vat = await l.Db.Surcharges.SingleAsync(s => s.IsVat);
        vat.Base = ChargeBase.Water;
        await l.Db.SaveChangesAsync();
        var senior = new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, null, 12, true, CanStack: false);
        var saved = await l.Discounts.SaveTypeAsync(null, senior, default);
        var charges = new ChargesService(l.Uow, TimeProvider.System);
        async Task<decimal[]> Try(DiscountTypeRequest? discount, SurchargeRequest? surcharge, Guid editing) =>
            (await charges.PreviewAsync(new(residential, 21m, new DateOnly(2027, 1, 2), 0m, editing, null, discount, surcharge), default)).Lines.Select(x => x.Amount).ToArray();

        (await Try(senior, null, saved.Id)).Should().Equal(442.89m, 53.15m, -22.14m);
        (await Try(senior with { ExemptsVat = true }, null, saved.Id)).Should().Equal(442.89m, 0m, -22.14m);

        // Editing the VAT itself, with the saved discount.
        await l.Discounts.SaveTypeAsync(saved.Id, senior with { ExemptsVat = true }, default);
        (await Try(null, new SurchargeRequest("E-VAT", 12m, null, true, SurchargeMethod.Percent), vat.Id)).Should().Equal(442.89m, 0m, -22.14m);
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
