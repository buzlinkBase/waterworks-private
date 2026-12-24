using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Charges;

/// <summary>Surcharges that follow the water charge (a percentage, power per m³), discounts that waive some of them, and charges set for one consumer.</summary>
public class FlexibleChargesTests
{
    // 20 m³ at 58.50 is 1,170.00, the water charge of the sample statement.
    private static readonly TariffTier[] Tiers = [new(null, 58.5m, 0m)];
    private static readonly Guid Fee = Guid.Parse("11111111-0000-0000-0000-000000000001");

    private static SurchargeInput Environmental(ChargeBase on = ChargeBase.Water) => new("Environmental fee", 12m, SurchargeMethod.Percent, Id: Fee, Base: on);
    private static DiscountInput Senior(decimal? max = null, bool waivesFee = true, DiscountConsumptionRule rule = DiscountConsumptionRule.OnlyIfBillAtMost, DiscountBase on = DiscountBase.WaterCharge) =>
        new("Senior citizen", DiscountMethod.Percent, 5m, max, null, AppliesTo: on, ConsumptionRule: rule, Waives: waivesFee ? [Fee] : null);

    private static BillComputation Bill(decimal consumption, DiscountInput[]? discounts = null, SurchargeInput[]? surcharges = null, ConsumerChargeInput[]? charges = null, TariffTier[]? tiers = null) =>
        BillCalculator.Compute(new BillInput(consumption, RateMethod.WholeUsageBracket, tiers ?? Tiers, 0m, discounts, null, null, surcharges, charges));

    // ── The calculation ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ADiscountThatWaivesASurcharge_LeavesItOff_AndTheDiscountIsOnTheWaterChargeOnly()
    {
        var senior = Bill(20m, [Senior()], [Environmental()]);
        var regular = Bill(20m, null, [Environmental()]);

        senior.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 1170m), (BillLineKind.Discount, -58.50m));
        senior.CurrentCharges.Should().Be(1111.50m);
        regular.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 1170m), (BillLineKind.Surcharge, 140.40m));
        regular.CurrentCharges.Should().Be(1310.40m);
    }

    [Fact]
    public void ADiscountThatWaivesNothing_LeavesTheSurchargeLine()
    {
        var bill = Bill(20m, [Senior(waivesFee: false)], [Environmental()]);

        bill.Lines.Select(l => l.Kind).Should().Equal(BillLineKind.Water, BillLineKind.Discount, BillLineKind.Surcharge);
        bill.CurrentCharges.Should().Be(1170m - 58.50m + 140.40m);
    }

    [Fact]
    public void AWaiver_OnlyCountsWhenTheDiscountIsGivenOnThatBill()
    {
        // 20 m³ is over this discount's 10 m³ limit, so it is not given and the fee is charged.
        var over = Bill(20m, [Senior(max: 10m)], [Environmental()]);
        var within = Bill(8m, [Senior(max: 10m)], [Environmental()]);

        over.Lines.Should().Contain(l => l.Kind == BillLineKind.Surcharge);
        within.Lines.Should().NotContain(l => l.Kind == BillLineKind.Surcharge);
    }

    [Fact]
    public void ASurchargeOnTheWaterAfterDiscounts_IsTakenFromWhatIsLeft()
    {
        var discount = new DiscountInput("Promo", DiscountMethod.Percent, 10m, null, null);

        var gross = Bill(20m, [discount], [Environmental(ChargeBase.Water)]);
        var net = Bill(20m, [discount], [Environmental(ChargeBase.NetWater)]);

        gross.Lines.Single(l => l.Kind == BillLineKind.Surcharge).Amount.Should().Be(140.40m);   // 12% of 1,170.00
        net.Lines.Single(l => l.Kind == BillLineKind.Surcharge).Amount.Should().Be(126.36m);     // 12% of 1,053.00
    }

    [Fact]
    public void APerCubicMeterSurcharge_IsTheAmountTimesTheUse()
    {
        var bill = Bill(20m, null, [new SurchargeInput("Power cost", 0.75m, SurchargeMethod.PerCubicMeter)]);

        var line = bill.Lines.Single(l => l.Kind == BillLineKind.Surcharge);
        (line.Amount, line.Quantity, line.Rate).Should().Be((15.00m, 20m, 0.75m));
        line.Description.Should().Contain("20 m³");
        Bill(0m, null, [new SurchargeInput("Power cost", 0.75m, SurchargeMethod.PerCubicMeter)]).Lines.Should().NotContain(l => l.Kind == BillLineKind.Surcharge);
    }

    [Fact]
    public void AConsumptionLimit_CanKeepTheDiscountOffABigBill_OrLimitItToTheFirstCubicMeters()
    {
        // Up to 10 m³ a fixed 150.00; above that the whole volume at 18.00 (21 m³ = 378.00).
        TariffTier[] tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];
        var all = new DiscountInput("Senior", DiscountMethod.Percent, 50m, 10m, null, ConsumptionRule: DiscountConsumptionRule.OnlyIfBillAtMost);
        var first = all with { ConsumptionRule = DiscountConsumptionRule.FirstCubicMetersOnly };

        Bill(21m, [all], null, null, tiers).Lines.Should().NotContain(l => l.Kind == BillLineKind.Discount, "21 m³ is over the 10 m³ limit");
        Bill(21m, [first], null, null, tiers).Lines.Single(l => l.Kind == BillLineKind.Discount).Amount.Should().Be(-75m, "half of the 150.00 the first 10 m³ cost");
        Bill(8m, [first], null, null, tiers).Lines.Single(l => l.Kind == BillLineKind.Discount).Amount.Should().Be(-75m, "within the limit it is the whole water charge");
    }

    [Fact]
    public void AFirstCubicMetersDiscount_OnWaterAndSurcharges_TakesTheSurchargesInFull()
    {
        TariffTier[] tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];
        var discount = new DiscountInput("Senior", DiscountMethod.Percent, 50m, 10m, null, AppliesTo: DiscountBase.WaterAndSurcharges, ConsumptionRule: DiscountConsumptionRule.FirstCubicMetersOnly);

        var bill = Bill(21m, [discount], [new SurchargeInput("Garbage", 25m)], null, tiers);

        bill.Lines.Single(l => l.Kind == BillLineKind.Discount).Amount.Should().Be(-87.50m, "half of 150.00 water + 25.00 garbage");
    }

    [Fact]
    public void AConsumerCharge_IsOneLineOfTheBill_AndPartOfTheCharges()
    {
        var id = Guid.NewGuid();
        var bill = Bill(20m, null, null, [new ConsumerChargeInput(id, "Installment (2 of 6)", 100m)]);

        var line = bill.Lines.Single(l => l.Kind == BillLineKind.ConsumerCharge);
        (line.Description, line.Amount, line.ConsumerChargeId).Should().Be(("Installment (2 of 6)", 100m, id));
        bill.CurrentCharges.Should().Be(1270m);
    }

    // ── The setup ──────────────────────────────────────────────────────────────────────────────────

    private static DiscountTypeRequest SeniorType(IReadOnlyList<Guid>? waives = null) =>
        new("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, null, 12, true, WaivedSurchargeIds: waives);

    [Fact]
    public async Task ADiscountType_KeepsTheSurchargesItWaives_AndCopiesThem_AndRefusesOnesThatDoNotExist()
    {
        await using var l = await Location.CreateAsync();
        var surcharges = new SurchargeService(l.Uow);
        var fee = await surcharges.SaveAsync(null, new SurchargeRequest("Environmental fee", 12m, null, true, SurchargeMethod.Percent), default);

        var saved = await l.Discounts.SaveTypeAsync(null, SeniorType([fee.Id]), default);
        var copy = await l.Discounts.CloneTypeAsync(saved.Id, default);
        var unknown = () => l.Discounts.SaveTypeAsync(saved.Id, SeniorType([Guid.NewGuid()]), default);

        saved.WaivedSurchargeIds.Should().Equal(fee.Id);
        copy.WaivedSurchargeIds.Should().Equal(fee.Id);
        await unknown.Should().ThrowAsync<RuleException>().WithMessage("*doesn't exist*");
        (await l.Discounts.SaveTypeAsync(saved.Id, SeniorType(), default)).WaivedSurchargeIds.Should().BeEmpty("saving without them stops waiving");
        (await l.Discounts.GetTypesAsync(default)).Single(t => t.Id == copy.Id).WaivedSurchargeIds.Should().Equal(fee.Id);
    }

    [Fact]
    public async Task ADiscountOnTheFirstCubicMeters_NeedsTheNumberOfCubicMeters()
    {
        await using var l = await Location.CreateAsync();

        var act = () => l.Discounts.SaveTypeAsync(null, SeniorType() with { MaxConsumption = null, ConsumptionRule = DiscountConsumptionRule.FirstCubicMetersOnly }, default);

        await act.Should().ThrowAsync<RuleException>().WithMessage("*number of cubic metres*");
        (await l.Discounts.SaveTypeAsync(null, SeniorType() with { ConsumptionRule = DiscountConsumptionRule.FirstCubicMetersOnly }, default)).ConsumptionRule.Should().Be("FirstCubicMetersOnly");
    }

    [Fact]
    public async Task ASurcharge_CanBePerCubicMeter_OrOnTheWaterAfterDiscounts_AndIsCheckedForEach()
    {
        await using var l = await Location.CreateAsync();
        var surcharges = new SurchargeService(l.Uow);

        var power = await surcharges.SaveAsync(null, new SurchargeRequest("Power cost", 0.75m, null, true, SurchargeMethod.PerCubicMeter), default);
        var fee = await surcharges.SaveAsync(null, new SurchargeRequest("Environmental fee", 12m, null, true, SurchargeMethod.Percent, Base: ChargeBase.NetWater), default);
        var fixedOnNet = await surcharges.SaveAsync(null, new SurchargeRequest("Garbage", 25m, null, true, Base: ChargeBase.NetWater), default);
        var zero = () => surcharges.SaveAsync(null, new SurchargeRequest("Free", 0m, null, true, SurchargeMethod.PerCubicMeter), default);

        (power.Method, power.Amount).Should().Be((SurchargeMethod.PerCubicMeter, 0.75m));
        fee.Base.Should().Be(ChargeBase.NetWater);
        fixedOnNet.Base.Should().Be(ChargeBase.Water, "a base only matters for a percentage");
        await zero.Should().ThrowAsync<RuleException>();
    }

    // ── Charges set for one consumer ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task AConsumerCharge_ShowsHowManyInstallmentsRemain_AndIsRefusedWhenBad()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var service = new ConsumerChargeService(l.Uow);

        var made = await service.SaveAsync(null, new ConsumerChargeRequest(ana.Id, " Installment: connection ", 250m, 6, new DateOnly(2026, 12, 1)), default);
        var book = await ConsumerChargeBook.LoadAsync(l.Db, [ana.Id], default);

        (made.Name, made.Amount, made.Bills, made.Billed, made.IsActive).Should().Be(("Installment: connection", 250m, 6, 0, true));
        book.For(ana.Id, new DateOnly(2026, 12, 8)).Single().Description.Should().Be("Installment: connection (1 of 6)");
        book.For(ana.Id, new DateOnly(2026, 11, 30)).Should().BeEmpty("it starts on the first of December");

        var free = () => service.SaveAsync(null, new ConsumerChargeRequest(ana.Id, "x", 0m, 3, new DateOnly(2026, 12, 1)), default);
        var cents = () => service.SaveAsync(null, new ConsumerChargeRequest(ana.Id, "x", 10.005m, 3, new DateOnly(2026, 12, 1)), default);
        var many = () => service.SaveAsync(null, new ConsumerChargeRequest(ana.Id, "x", 10m, 121, new DateOnly(2026, 12, 1)), default);
        var nobody = () => service.SaveAsync(null, new ConsumerChargeRequest(Guid.NewGuid(), "x", 10m, 3, new DateOnly(2026, 12, 1)), default);
        await free.Should().ThrowAsync<RuleException>();
        await cents.Should().ThrowAsync<RuleException>();
        await many.Should().ThrowAsync<RuleException>();
        await nobody.Should().ThrowAsync<NotFoundException>();

        var stopped = await service.SaveAsync(made.Id, new ConsumerChargeRequest(ana.Id, "Installment: connection", 250m, 6, new DateOnly(2026, 12, 1)), default);
        stopped.Id.Should().Be(made.Id);
        (await service.SetActiveAsync(made.Id, false, default)).IsActive.Should().BeFalse();
        (await ConsumerChargeBook.LoadAsync(l.Db, [ana.Id], default)).For(ana.Id, new DateOnly(2026, 12, 8)).Should().BeEmpty("a stopped charge is not billed");
    }
}
