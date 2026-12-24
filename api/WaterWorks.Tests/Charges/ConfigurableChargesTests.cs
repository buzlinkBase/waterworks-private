using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Charges;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Charges;

/// <summary>Charges, penalties and discounts a location names and shapes itself.</summary>
public class ConfigurableChargesTests
{
    private static readonly TariffTier[] Tiers = [new(10, 0m, 150m), new(null, 18m, 0m)]; // 21 m³ whole-usage = 378.00

    private static BillComputation Bill(IReadOnlyList<DiscountInput>? discounts = null, IReadOnlyList<SurchargeInput>? surcharges = null, IReadOnlyList<PenaltyInput>? penalties = null) =>
        BillCalculator.Compute(new BillInput(21m, RateMethod.WholeUsageBracket, Tiers, 0m, discounts, penalties, null, surcharges));

    private static PenaltyRequest Penalty(string name, decimal value = 10m, PenaltyMethod method = PenaltyMethod.Percent, string? label = null, decimal? min = null, decimal? max = null,
        int sort = 0, PenaltyRecurrence recurrence = PenaltyRecurrence.Once) =>
        new(name, true, method, value, 0, recurrence, null, min, max, null, null, null, label, sort);

    // ── Surcharges ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void APercentSurcharge_IsTakenFromTheWaterCharge_WithItsFloorAndCeiling()
    {
        Bill(surcharges: [new("Sewer", 10m, SurchargeMethod.Percent)]).Lines.Single(l => l.Kind == BillLineKind.Surcharge)
            .Should().Match<ComputedLine>(l => l.Amount == 37.80m && l.Description == "Sewer (10%)");
        Bill(surcharges: [new("Sewer", 10m, SurchargeMethod.Percent, 50m, null)]).Lines.Single(l => l.Kind == BillLineKind.Surcharge).Amount.Should().Be(50m);
        Bill(surcharges: [new("Sewer", 10m, SurchargeMethod.Percent, null, 20m)]).Lines.Single(l => l.Kind == BillLineKind.Surcharge).Amount.Should().Be(20m);
        Bill(surcharges: [new("Garbage", 25m)]).Lines.Single(l => l.Kind == BillLineKind.Surcharge).Amount.Should().Be(25m);
    }

    [Fact]
    public async Task ASurcharge_IsValidatedByItsMethod_IsDatedAndCloned()
    {
        await using var l = await Location.CreateAsync();
        var service = new SurchargeService(l.Uow);
        foreach (var bad in new[] { new SurchargeRequest("Sewer", 0m, null, true, SurchargeMethod.Percent), new SurchargeRequest("Sewer", 101m, null, true, SurchargeMethod.Percent),
                     new SurchargeRequest("Sewer", 5m, null, true, SurchargeMethod.Percent, 20m, 10m), new SurchargeRequest("Sewer", 5m, null, true, EffectiveFrom: new DateOnly(2027, 2, 1), EffectiveTo: new DateOnly(2027, 1, 1)) })
            await ((Func<Task>)(() => service.SaveAsync(null, bad, default))).Should().ThrowAsync<RuleException>();

        var made = await service.SaveAsync(null, new SurchargeRequest("Sewer", 10m, null, true, SurchargeMethod.Percent, EffectiveFrom: new DateOnly(2027, 1, 1), EffectiveTo: new DateOnly(2027, 6, 30)), default);
        var copy = await service.CloneAsync(made.Id, default);
        (copy.Name, copy.IsActive, copy.Method, copy.Amount).Should().Be(("Sewer (copy)", false, SurchargeMethod.Percent, 10m));

        var book = await SurchargeBook.LoadAsync(l.Db, default);
        var classification = (await l.ResidentialAsync()).Id;
        book.For(classification, new DateOnly(2027, 3, 1)).Should().ContainSingle();
        book.For(classification, new DateOnly(2026, 12, 1)).Should().BeEmpty("outside its dates");
        book.For(classification, new DateOnly(2027, 7, 1)).Should().BeEmpty();
    }

    // ── Discounts ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ADiscount_CanBeTakenFromTheWaterAndTheSurcharges_AndHasItsOwnWords()
    {
        var water = new DiscountInput("Senior", DiscountMethod.Percent, 10m, null, null);
        var both = new DiscountInput("Senior", DiscountMethod.Percent, 10m, null, null, "SR", DiscountBase.WaterAndSurcharges, LabelTemplate: "{name} {value} off ({code})");
        var surcharges = new SurchargeInput[] { new("Garbage", 100m) };

        Bill([water], surcharges).Lines.Single(l => l.Kind == BillLineKind.Discount).Amount.Should().Be(-37.80m);
        var line = Bill([both], surcharges).Lines.Single(l => l.Kind == BillLineKind.Discount);
        (line.Amount, line.Description).Should().Be((-47.80m, "Senior 10% off (SR)"));
    }

    [Fact]
    public void Discounts_AreTakenInTheOrderGiven_ANonStackingOneIsGivenOnlyAlone_AndACeilingLimitsIt()
    {
        var first = new DiscountInput("A", DiscountMethod.Percent, 50m, null, null);
        var alone = new DiscountInput("B", DiscountMethod.Percent, 50m, null, null, CanStack: false);

        Bill([first, alone]).Lines.Where(l => l.Kind == BillLineKind.Discount).Select(l => l.Amount).Should().Equal(-189m);
        Bill([alone, first]).Lines.Where(l => l.Kind == BillLineKind.Discount).Select(l => l.Amount).Should().Equal(-189m);
        Bill([first, first with { Name = "C" }]).Lines.Where(l => l.Kind == BillLineKind.Discount).Select(l => l.Amount).Should().Equal(-189m, -94.50m);

        Bill([first with { MaxAmountPerBill = 100m }]).Lines.Single(l => l.Kind == BillLineKind.Discount).Amount.Should().Be(-100m);
    }

    [Fact]
    public async Task ADiscountType_KeepsItsPriorityAndSettings_IsValidated_AndCloned()
    {
        await using var l = await Location.CreateAsync();
        var made = await l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SR", "Senior", DiscountMethod.Percent, 20m, 30m, null, 12, true,
            DiscountBase.WaterAndSurcharges, 5, false, 200m, "{name} {value}", new DateOnly(2027, 1, 1), null), default);
        (made.AppliesTo, made.SortOrder, made.CanStack, made.MaxAmountPerBill, made.LabelTemplate).Should().Be(("WaterAndSurcharges", 5, false, 200m, "{name} {value}"));

        var bad = () => l.Discounts.SaveTypeAsync(made.Id, new DiscountTypeRequest("SR", "Senior", DiscountMethod.Percent, 20m, 30m, null, 12, true, LabelTemplate: "{amount}"), default);
        await bad.Should().ThrowAsync<RuleException>();

        var copy = await l.Discounts.CloneTypeAsync(made.Id, default);
        (copy.Name, copy.Code, copy.IsActive, copy.SortOrder).Should().Be(("Senior (copy)", "SR-2", false, 5));
    }

    // ── Penalties ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ABillText_OnlyAcceptsTheTokensItsKindOffers()
    {
        LabelTemplate.Clean(" {name} on {bill} ", LabelTemplate.PenaltyTokens).Should().Be("{name} on {bill}");
        LabelTemplate.Clean("  ", LabelTemplate.PenaltyTokens).Should().BeNull();
        foreach (var bad in new[] { "{code}", "{name", "name}", "{{name}}" })
            ((Action)(() => LabelTemplate.Clean(bad, LabelTemplate.PenaltyTokens))).Should().Throw<RuleException>(bad);
    }

    [Fact]
    public void APenaltyFloorAndCeiling_LimitWhatOneLineCharges()
    {
        var rule = new PenaltyRule { Name = "Late", Method = PenaltyMethod.Percent, Value = 10m, MinAmount = 50m };
        PenaltyBook.Price(rule, 378m, 378m, 0m, "B-1")!.Value.Amount.Should().Be(50m);
        rule.MinAmount = null; rule.MaxAmount = 20m;
        PenaltyBook.Price(rule, 378m, 378m, 0m, "B-1")!.Value.Amount.Should().Be(20m);
        rule.MaxAmount = null; rule.CapPercent = 5m;
        PenaltyBook.Price(rule, 378m, 378m, 10m, "B-1")!.Value.Amount.Should().Be(8.90m, "the cap counts what was already charged");
        PenaltyBook.Price(rule, 378m, 378m, 18.90m, "B-1").Should().BeNull();
    }

    [Fact]
    public async Task SeveralPenaltyTypes_EachChargeOnTheSameOverdueBill_WithTheirOwnNamesAndText()
    {
        var s = await PenaltyTests.SetUpAsync(Penalty("Late fee", sort: 1));
        await using var _ = s.L;
        await s.L.Penalties.SaveAsync(null, Penalty("Collection fee", 25m, PenaltyMethod.Flat, "{name}: bill {bill}", sort: 2), default);

        var bill = await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m));

        bill.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => (l.Description, l.Amount)).Should().Equal(
            ("Late fee on bill B-00000001 (10% of 378.00 unpaid)", 37.80m), ("Collection fee: bill B-00000001", 25m));
    }

    [Fact]
    public async Task EachPenaltyType_CountsItsOwnOnceOnlyCharge_SoRunningAgainNeverDoublesEither()
    {
        var s = await PenaltyTests.SetUpAsync(Penalty("Late fee", sort: 1));
        await using var _ = s.L;
        await s.L.Penalties.SaveAsync(null, Penalty("Collection fee", 25m, PenaltyMethod.Flat, sort: 2), default);

        var run = await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m);
        var again = await s.L.BillRuns.GenerateAsync(new GenerateRequest(run.PeriodId, BillRunScope.Location, null), default);
        (await PenaltyTests.OnlyBillAsync(s.L, again)).Lines.Count(l => l.Kind == BillLineKind.Penalty).Should().Be(2);

        await s.L.BillRuns.PostAsync(again.Id, default);
        var next = await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 2, 140m));
        next.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => l.Amount).Should().BeEquivalentTo([15m, 25m], "only January's bill is new; December's was charged by both types in January");
        (await s.L.Db.BillLines.Where(x => x.Kind == BillLineKind.Penalty && x.PenaltyRuleId != null).CountAsync()).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task APenaltyTypeOutsideItsDatesOrClassification_ChargesNothing()
    {
        var s = await PenaltyTests.SetUpAsync(Penalty("Late fee") with { EffectiveTo = new DateOnly(2026, 12, 31) });
        await using var _ = s.L;
        (await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);

        var other = await Location.CreateAsync();
        var commercial = (await other.Master.GetClassificationsAsync(default)).First(c => c.Name != "Residential").Id;
        var t = await PenaltyTests.SetUpAsync(Penalty("Commercial only") with { ClassificationId = commercial }, existing: other);
        await using var _2 = t.L;
        (await PenaltyTests.OnlyBillAsync(t.L, await PenaltyTests.BillMonthAsync(t, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);
    }

    [Fact]
    public async Task APenaltyType_IsValidated_NamedUniquely_AndCloned()
    {
        await using var l = await Location.CreateAsync();
        await l.Penalties.SaveAsync(null, Penalty("Late fee"), default);
        foreach (var bad in new[] { Penalty("Late fee"), Penalty(" "), Penalty("X", 0m), Penalty("X", label: "{code}"), Penalty("X", min: 30m, max: 10m), Penalty("X") with { EffectiveFrom = new DateOnly(2027, 2, 1), EffectiveTo = new DateOnly(2027, 1, 1) } })
            await ((Func<Task>)(() => l.Penalties.SaveAsync(null, bad, default))).Should().ThrowAsync<RuleException>();

        var first = (await l.Penalties.ListAsync(default)).Single();
        var copy = await l.Penalties.CloneAsync(first.Id, default);
        (copy.Name, copy.IsEnabled).Should().Be(("Late fee (copy)", false));
    }

    // ── Words, presets and the try-out bill ────────────────────────────────────────────────────────

    [Fact]
    public async Task TheLocationsWords_FallBackToTheDefaults_AndAreSaved()
    {
        await using var l = await Location.CreateAsync();
        var service = new ChargesService(l.Uow, l.Time);
        (await service.GetTerminologyAsync(default)).Should().Be(Terminology.Default);

        (await service.SaveTerminologyAsync(new("Late fee", "Concession", "Add-on"), default)).Should().Be(new Terminology("Late fee", "Concession", "Add-on"));
        (await service.SaveTerminologyAsync(new("Interest", "Concession", "Add-on"), default)).Penalty.Should().Be("Interest");
        (await l.Db.LocationSettings.CountAsync(s => s.Key.StartsWith("labels."))).Should().Be(3, "saving again changes the rows");
        await ((Func<Task>)(() => service.SaveTerminologyAsync(new(" ", "A", "B"), default))).Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task ANewLocation_GetsTheStarterPresetsOnce_EachCouldBeSavedAsACharge_AndRemovingThemStaysRemoved()
    {
        await using var l = await Location.CreateAsync();
        var service = new ChargePresetService(l.Uow);
        var presets = await service.ListAsync(default);
        (presets.Penalties.Count, presets.Discounts.Count, presets.Surcharges.Count).Should().Be((3, 5, 3));
        (await service.ListAsync(default)).Penalties.Should().HaveCount(3, "listing again doesn't seed again");

        foreach (var p in presets.Penalties) await l.Penalties.SaveAsync(null, p.Values with { Name = $"{p.Values.Name} {p.Id}" }, default);
        foreach (var p in presets.Discounts) await l.Discounts.SaveTypeAsync(null, p.Values, default);
        foreach (var p in presets.Surcharges) await new SurchargeService(l.Uow).SaveAsync(null, p.Values, default);

        foreach (var p in presets.Penalties) await service.DeleteAsync(p.Id, default);
        foreach (var p in presets.Discounts) await service.DeleteAsync(p.Id, default);
        var rest = presets.Surcharges.Select(p => p.Id).ToList();
        foreach (var id in rest.Take(rest.Count - 1)) await service.DeleteAsync(id, default);
        var last = await service.DeleteAsync(rest[^1], default);
        (last.Penalties.Count + last.Discounts.Count + last.Surcharges.Count).Should().Be(0, "a location that removed them all isn't given them again");
    }

    private static JsonElement Values(object request) => JsonSerializer.SerializeToElement(request, ChargePresetService.Json);

    [Fact]
    public async Task APreset_IsAddedChangedAndRemoved_ByTheLocation_AndMustBeSomethingThatCouldBeSaved()
    {
        await using var l = await Location.CreateAsync();
        var service = new ChargePresetService(l.Uow);
        var made = await service.SaveAsync(null, new(ChargeKind.Penalty, "Quarterly fee", "5% each quarter", Values(Penalty("Quarterly fee", 5m)), 9), default);
        var preset = made.Penalties.Single(p => p.Title == "Quarterly fee");
        (preset.Description, preset.Values.Value, preset.SortOrder).Should().Be(("5% each quarter", 5m, 9));

        var changed = await service.SaveAsync(preset.Id, new(ChargeKind.Penalty, "Quarterly fee", "6% each quarter", Values(Penalty("Quarterly fee", 6m))), default);
        changed.Penalties.Single(p => p.Id == preset.Id).Values.Value.Should().Be(6m);

        foreach (var bad in new (ChargeKind, object)[] { (ChargeKind.Penalty, Penalty("X", 0m)), (ChargeKind.Penalty, Penalty("X", label: "{code}")), (ChargeKind.Penalty, Penalty(" ")),
                     (ChargeKind.Surcharge, new SurchargeRequest("S", 101m, null, true, SurchargeMethod.Percent)), (ChargeKind.Discount, new DiscountTypeRequest("", "D", DiscountMethod.Percent, 5m, null, null, 12, true)) })
            await ((Func<Task>)(() => service.SaveAsync(null, new(bad.Item1, "Bad", null, Values(bad.Item2)), default))).Should().ThrowAsync<RuleException>();
        await ((Func<Task>)(() => service.SaveAsync(null, new(ChargeKind.Penalty, "Quarterly fee", null, Values(Penalty("Other"))), default))).Should().ThrowAsync<RuleException>("titles are unique per kind");
        await ((Func<Task>)(() => service.SaveAsync(preset.Id, new(ChargeKind.Surcharge, "Quarterly fee", null, Values(new SurchargeRequest("S", 5m, null, true))), default))).Should().ThrowAsync<RuleException>("a kind can't change");
        await ((Func<Task>)(() => service.SaveAsync(null, new(ChargeKind.Penalty, "Empty", null, JsonSerializer.SerializeToElement("not an object")), default))).Should().ThrowAsync<RuleException>();

        (await service.DeleteAsync(preset.Id, default)).Penalties.Should().NotContain(p => p.Id == preset.Id);
        await ((Func<Task>)(() => service.DeleteAsync(preset.Id, default))).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task OneLocationsPresets_AreNotAnotherLocations()
    {
        await using var a = await Location.CreateAsync();
        await using var b = await Location.CreateAsync();
        await new ChargePresetService(a.Uow).SaveAsync(null, new(ChargeKind.Penalty, "Only in A", null, Values(Penalty("Only in A"))), default);
        (await new ChargePresetService(b.Uow).ListAsync(default)).Penalties.Should().NotContain(p => p.Title == "Only in A");
    }

    [Fact]
    public async Task TheTryOutBill_UsesTheSavedChargesAndTheDraft_ThroughTheSameCalculation()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        var residential = (await s.L.ResidentialAsync()).Id;
        await new SurchargeService(s.L.Uow).SaveAsync(null, new SurchargeRequest("Garbage", 25m, null, true), default);
        var charges = new ChargesService(s.L.Uow, s.L.Time);

        var preview = await charges.PreviewAsync(new(residential, 21m, new DateOnly(2027, 1, 8), 378m, null, Penalty("Late fee"), null, null), default);
        preview.Lines.Select(x => (x.Kind, x.Amount)).Should().Equal(("Water", 378m), ("Penalty", 37.80m), ("Surcharge", 25m));
        preview.CurrentCharges.Should().Be(440.80m);

        var draft = new SurchargeRequest("Sewer", 10m, null, true, SurchargeMethod.Percent);
        (await charges.PreviewAsync(new(residential, 21m, new DateOnly(2027, 1, 8), 0m, null, null, null, draft), default)).CurrentCharges.Should().Be(378m + 25m + 37.80m);
        await ((Func<Task>)(() => charges.PreviewAsync(new(Guid.NewGuid(), 21m, null, 0m, null, null, null, null), default))).Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task TheTryOutBill_FindsAPriceListThatIsOnlyForOneMeterSize_AndOffersTheSizes()
    {
        await using var l = await Location.CreateAsync();
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("Res01", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, "1/2", 10m, 0m, 150m), new RateTierRequest(residential, "1/2", null, 18m, 0m)]), default);
        var charges = new ChargesService(l.Uow, l.Time);

        var preview = await charges.PreviewAsync(new(residential, 21m, null, 0m, null, null, null, null), default);
        (preview.MeterSize, preview.CurrentCharges).Should().Be(("1/2", 378m));
        preview.Sizes.Should().Equal("1/2");
        (await charges.PreviewAsync(new(residential, 21m, null, 0m, null, null, null, null, "1/2"), default)).CurrentCharges.Should().Be(378m);
        await ((Func<Task>)(() => charges.PreviewAsync(new(residential, 21m, null, 0m, null, null, null, null, "3/4"), default))).Should().ThrowAsync<RuleException>().WithMessage("*3/4 meter*");
    }

    [Fact]
    public async Task AnExistingRule_KeepsBillingTheWayItDid()
    {
        var s = await PenaltyTests.SetUpAsync();
        await using var _ = s.L;
        var rule = (await s.L.Penalties.ListAsync(default)).Single();
        (rule.Name, rule.LabelTemplate, rule.SortOrder).Should().Be(("Penalty", null, 0));
        (await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m))).Lines[1].Description.Should().Be("Penalty on bill B-00000001 (10% of 378.00 unpaid)");
    }
}
