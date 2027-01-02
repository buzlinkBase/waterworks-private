using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Import;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Import;

public class MasterImportTests
{
    /// <summary>A file of this kind: each line gives its cells in header order; lines are numbered from 2.</summary>
    private static MasterImportRequest File(string kind, string?[][] lines, string key = "k1", bool skip = false) =>
        new(key, "file.xlsx", skip, lines.Select((cells, i) => new MasterImportRow(i + 2,
            MasterImportService.Headers[kind].Zip(cells).ToDictionary(p => p.First, p => p.Second))).ToList());

    private static string?[] L(params string?[] cells) => cells;

    [Fact]
    public async Task Structure_AddsEachPlaceOnce_AndLeavesTheOnesAlreadyThere()
    {
        await using var l = await Location.CreateAsync();
        await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");
        var file = File(ImportKinds.Structure, [L("poblacion", "Zone 1", "Route A"), L("Poblacion", "Zone 1", "Route B"), L("Poblacion", "Zone 2", null), L("San Jose", null, null)]);

        var preview = await l.Masters.PreviewAsync(ImportKinds.Structure, file, default);
        (await l.Db.Barangays.CountAsync()).Should().Be(1, "a check changes nothing");
        var result = await l.Masters.CommitAsync(ImportKinds.Structure, file, default);

        (preview.Total, preview.Valid, preview.Invalid, preview.Unchanged).Should().Be((4, 3, 0, 1));
        (result.Imported, result.Unchanged).Should().Be((3, 1));
        (await l.Db.Barangays.Select(b => b.Name).OrderBy(n => n).ToListAsync()).Should().Equal("Poblacion", "San Jose");
        (await l.Db.Zones.Select(z => z.Name).OrderBy(n => n).ToListAsync()).Should().Equal("Zone 1", "Zone 2");
        (await l.Db.Routes.Select(r => r.Zone.Name + "/" + r.Name).OrderBy(n => n).ToListAsync()).Should().Equal("Zone 1/Route A", "Zone 1/Route B");
    }

    [Fact]
    public async Task Structure_RefusesARouteWithoutItsZone_AndAPlaceUnderAnInactiveOne()
    {
        await using var l = await Location.CreateAsync();
        await l.AddRouteAsync("Old Town", "Zone 1", "Route A");
        (await l.Db.Barangays.SingleAsync()).IsActive = false;
        await l.Db.SaveChangesAsync();

        var preview = await l.Masters.PreviewAsync(ImportKinds.Structure, File(ImportKinds.Structure, [L("Poblacion", null, "Route A"), L(null, "Zone 1", null), L("Old Town", "Zone 2", null)]), default);

        preview.Valid.Should().Be(0);
        preview.Problems.Select(p => (p.Row, p.Errors.Single())).Should().Equal(
            (2, "Give the zone of this route."), (3, "Barangay is required."), (4, "Barangay 'Old Town' is inactive. Make it active first."));
    }

    [Fact]
    public async Task Classifications_GetCodesAndOrder_AndATakenCodeIsRefused()
    {
        await using var l = await Location.CreateAsync();
        var before = await l.Db.Classifications.CountAsync();

        var file = File(ImportKinds.Classifications, [L("Residential", null, null), L("Public Tap", null, null), L("Bulk", "BLK", "50"), L("Other", "RES", null), L("Bulk", null, null)]);
        var preview = await l.Masters.PreviewAsync(ImportKinds.Classifications, file, default);
        await l.Masters.CommitAsync(ImportKinds.Classifications, file with { SkipInvalid = true }, default);

        (preview.Valid, preview.Unchanged).Should().Be((2, 1));
        preview.Problems.Select(p => p.Errors.Single()).Should().Equal("Code RES is already used.", "Bulk appears twice in the file.");
        (await l.Db.Classifications.CountAsync()).Should().Be(before + 2);
        (await l.Db.Classifications.SingleAsync(c => c.Name == "Public Tap")).Code.Should().Be("PUBLICTAP");
        (await l.Db.Classifications.SingleAsync(c => c.Code == "BLK")).SortOrder.Should().Be(50);
    }

    [Fact]
    public async Task Meters_GoInStock_WithABrandTheLocationHas()
    {
        await using var l = await Location.CreateAsync();
        await l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null)]), default);
        var file = File(ImportKinds.Meters, [L("0001", "Itron", "1/2", "Spare"), L("0002", "Nobody", null, null), L(null, null, null, null)], "k2");

        var preview = await l.Masters.PreviewAsync(ImportKinds.Meters, file, default);
        await l.Masters.CommitAsync(ImportKinds.Meters, file with { SkipInvalid = true }, default);

        preview.Problems.Should().HaveCount(2);
        var meter = await l.Db.Meters.Include(m => m.Brand).SingleAsync();
        (meter.MeterNo, meter.Brand!.Name, meter.Size, meter.MeterState).Should().Be(("0001", "Itron", "1/2", MeterStatus.InStock));
    }

    [Fact]
    public async Task Charges_FollowTheRulesOfTheirForms()
    {
        await using var l = await Location.CreateAsync();

        await l.Masters.CommitAsync(ImportKinds.Surcharges, File(ImportKinds.Surcharges, [L("Environmental fee", "Percent", "5", "Residential", null, "100", "2027-01-01", null)], "s"), default);
        await l.Masters.CommitAsync(ImportKinds.Penalties, File(ImportKinds.Penalties, [L("Late payment", null, "10", "5", "Every bill", "20", null, null, null)], "p"), default);
        await l.Masters.CommitAsync(ImportKinds.Discounts, File(ImportKinds.Discounts, [L("Barangay hall", null, "Fixed amount", "50", "30", "ID, Letter", null, "Ord. 5", "Yes", null, null, null),
            L("Senior citizen", null, null, "5", "30", null, null, null, "Yes", null, null, null), L("PWD", null, null, "5", "30", null, null, null, "Yes", "Yes", null, null)], "d"), default);
        var bad = await l.Masters.PreviewAsync(ImportKinds.Surcharges, File(ImportKinds.Surcharges,
            [L("A", "Percent", "500", null, null, null, null, null), L("B", "By moon", "5", null, null, null, null, null), L("C", null, "x", null, null, null, null, null), L("D", null, "5", "Nobody", null, null, null, null), L("Environmental fee", null, "9", null, null, null, null, null)]), default);

        var surcharge = await l.Db.Surcharges.SingleAsync(s => s.Name == "Environmental fee");
        (surcharge.Method, surcharge.Amount, surcharge.MaxAmount, surcharge.IsActive, surcharge.EffectiveFrom).Should().Be((SurchargeMethod.Percent, 5m, (decimal?)100m, true, (DateOnly?)new DateOnly(2027, 1, 1)));
        var penalty = await l.Db.PenaltyRules.SingleAsync(p => p.Name == "Late payment");
        (penalty.IsEnabled, penalty.Method, penalty.Value, penalty.GraceDays, penalty.Recurrence).Should().Be((true, PenaltyMethod.Percent, 10m, 5, PenaltyRecurrence.EveryBill));
        var discount = await l.Db.DiscountTypes.SingleAsync(d => d.Name == "Barangay hall");
        (discount.Code, discount.Method, discount.ValidityMonths, discount.RequiresIdNumber, discount.CanStack, discount.RequiredDocuments).Should().Be(("BARANGAYHALL", DiscountMethod.Fixed, 12, true, true, "ID\nLetter"));
        (await l.Db.DiscountTypes.SingleAsync(d => d.Name == "Senior citizen")).CanStack.Should().BeFalse("a senior discount is never added to another");
        (await l.Db.DiscountTypes.SingleAsync(d => d.Name == "PWD")).CanStack.Should().BeTrue("the file says so");
        (bad.Valid, bad.Unchanged).Should().Be((0, 1));
        bad.Problems.Select(p => p.Row).Should().Equal(2, 3, 4, 5);
    }

    private static MasterImportRequest Named(string key, params (string Header, string Value)[][] rows) =>
        new(key, "file.xlsx", false, rows.Select((r, i) => new MasterImportRow(i + 2, r.ToDictionary(c => c.Header, c => (string?)c.Value))).ToList());

    [Fact]
    public async Task Charges_TakeEverySettingOfTheirForms()
    {
        await using var l = await Location.CreateAsync(vat: true);
        await l.Masters.CommitAsync(ImportKinds.Surcharges, Named("s", [("Name", "Garbage fee"), ("Amount", "50")], [("Name", "Green fee"), ("Method", "Percent"), ("Amount", "5"), ("Taken from", "water after discounts")]), default);
        await l.Masters.CommitAsync(ImportKinds.Penalties, Named("p", [("Name", "Late"), ("Amount", "10"), ("Least amount", "20"), ("Most amount", "200"), ("Bill text", "{name} on {bill}")]), default);
        await l.Masters.CommitAsync(ImportKinds.Discounts, Named("d", [("Name", "Lifeline"), ("Amount", "10"), ("Most consumption", "10"), ("Limit means", "Discount only the first m³"),
            ("Taken from", "Water and surcharges"), ("Most per bill", "75"), ("Waived charges", "garbage FEE"), ("Bill text", "{name} {value}"), ("No E-VAT", "Yes")]), default);
        (await l.Db.DiscountTypes.SingleAsync(d => d.Name == "Lifeline")).ExemptsVat.Should().BeTrue();

        (await l.Db.Surcharges.SingleAsync(s => s.Name == "Green fee")).Base.Should().Be(ChargeBase.NetWater);
        (await l.Db.Surcharges.SingleAsync(s => s.Name == "Garbage fee")).Base.Should().Be(ChargeBase.Water);
        var penalty = await l.Db.PenaltyRules.SingleAsync(p => p.Name == "Late");
        (penalty.MinAmount, penalty.MaxAmount, penalty.LabelTemplate).Should().Be((20m, 200m, "{name} on {bill}"));
        var discount = await l.Db.DiscountTypes.Include(d => d.Waivers).ThenInclude(w => w.Surcharge).SingleAsync(d => d.Name == "Lifeline");
        (discount.ConsumptionRule, discount.AppliesTo, discount.MaxAmountPerBill, discount.LabelTemplate).Should().Be((DiscountConsumptionRule.FirstCubicMetersOnly, DiscountBase.WaterAndSurcharges, 75m, "{name} {value}"));
        discount.Waivers.Single().Surcharge.Name.Should().Be("Garbage fee");

        var bad = await l.Masters.PreviewAsync(ImportKinds.Discounts, Named("x", [("Name", "A"), ("Amount", "5"), ("Waived charges", "E-VAT")], [("Name", "B"), ("Amount", "5"), ("Waived charges", "Nothing")]), default);
        bad.Problems.Select(p => p.Errors.Single()).Should().SatisfyRespectively(e => e.Should().Contain("can't waive"), e => e.Should().Contain("Unknown surcharge 'Nothing'"));
    }

    [Theory]
    [InlineData("VAT"), InlineData("EVAT"), InlineData("E-VAT 12%"), InlineData("Value Added Tax")]
    public async Task ASecondVat_IsRefused(string name)
    {
        await using var l = await Location.CreateAsync(vat: true);
        var preview = await l.Masters.PreviewAsync(ImportKinds.Surcharges, Named("s", [("Name", name), ("Method", "Percent"), ("Amount", "12")], [("Name", "E-VAT"), ("Method", "Percent"), ("Amount", "12")], [("Name", "Private road fee"), ("Amount", "12")]), default);
        (preview.Valid, preview.Unchanged).Should().Be((1, 1));
        preview.Problems.Single().Errors.Single().Should().Contain("charge it twice");
    }

    [Fact]
    public async Task TheSameKey_LoadsOnce_AndALongerFileAddsOnlyWhatIsNew()
    {
        await using var l = await Location.CreateAsync();
        var first = await l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null)]), default);
        var again = await l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null)]), default);
        var longer = await l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null), L("Sensus", null)], "k2"), default);
        var nothing = () => l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null)], "k3"), default);

        (first.Repeated, again.Repeated, again.BatchId).Should().Be((false, true, first.BatchId));
        (longer.Imported, longer.Unchanged).Should().Be((1, 1));
        await nothing.Should().ThrowAsync<RuleException>().WithMessage("There is no new row*");
    }

    [Fact]
    public async Task AProblemRow_StopsTheLoad_UnlessItIsSkipped()
    {
        await using var l = await Location.CreateAsync();
        var load = () => l.Masters.CommitAsync(ImportKinds.MeterBrands, File(ImportKinds.MeterBrands, [L("Itron", null), L(null, "X")]), default);

        await load.Should().ThrowAsync<RuleException>().WithMessage("1 row(s) have problems*");
        (await l.Db.MeterBrands.AnyAsync(b => b.Name == "Itron")).Should().BeFalse();
    }

    [Fact]
    public async Task ALoad_OfOneLocation_NeverTouchesOrSeesAnother()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var file = File(ImportKinds.Structure, [L("Poblacion", "Zone 1", "Route A")]);

        await a.Masters.CommitAsync(ImportKinds.Structure, file, default);
        (await b.Db.Barangays.CountAsync()).Should().Be(0);
        var result = await b.Masters.CommitAsync(ImportKinds.Structure, file, default);

        (result.Repeated, result.Imported).Should().Be((false, 1));
        (await a.Db.Barangays.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task EveryTemplate_HasItsHeaders_AndDropdowns()
    {
        await using var l = await Location.CreateAsync();
        await l.AddRouteAsync();
        l.Db.MeterBrands.Add(new MeterBrand { Code = "ITRON", Name = "Itron" });
        l.Db.Meters.Add(new Meter { MeterNo = "M-0", Size = "1/2" });
        l.Db.DiscountTypes.Add(new DiscountType { Code = "SENIOR", Name = "Senior citizen", Value = 5, ValidityMonths = 12 });
        l.Db.FeeTypes.Add(new FeeType { Code = "DEP", Name = "Meter deposit", IsDeposit = true });
        await l.Db.SaveChangesAsync();
        var dropdowns = new Dictionary<string, string[]>
        {
            [ImportKinds.Structure] = ["Barangay"], [ImportKinds.Classifications] = [], [ImportKinds.MeterBrands] = [],
            [ImportKinds.Meters] = ["Meter brand", "Meter size"], [ImportKinds.Surcharges] = ["Method", "Classification", "Taken from"],
            [ImportKinds.Penalties] = ["Method", "Repeat", "Classification"], [ImportKinds.Discounts] = ["Method", "Needs ID number", "Combines", "Limit means", "Taken from", "No E-VAT"],
            [ImportKinds.Rates] = ["Classification", "Meter size"],
            [ImportKinds.ConsumerDiscounts] = ["Discount"], [ImportKinds.ConsumerInstallments] = [], [ImportKinds.ConsumerDeposits] = ["What it is for"],
        };

        foreach (var (kind, headers) in MasterImportService.Headers)
        {
            using var workbook = new XLWorkbook(new MemoryStream(await l.Masters.TemplateAsync(kind, default)));
            var sheet = workbook.Worksheet(1);
            sheet.Row(1).CellsUsed().Select(c => c.GetString()).Should().Equal(headers);
            sheet.LastRowUsed()!.RowNumber().Should().Be(1);
            sheet.DataValidations.Select(v => sheet.Cell(1, v.Ranges.First().FirstColumn().ColumnNumber()).GetString()).Should().BeEquivalentTo(dropdowns[kind], kind);
            TemplateCopy.Keep(workbook, kind);
        }
    }

    [Fact]
    public async Task AnUnknownKind_IsNotFound()
    {
        await using var l = await Location.CreateAsync();
        var preview = () => l.Masters.PreviewAsync("shoes", new MasterImportRequest(null, null, false, [new(2, new Dictionary<string, string?>())]), default);
        await preview.Should().ThrowAsync<NotFoundException>();
    }
}

/// <summary>Keeps a template for a look in Excel itself, when a folder is named.</summary>
internal static class TemplateCopy
{
    public static void Keep(XLWorkbook workbook, string name)
    {
        if (Environment.GetEnvironmentVariable("WATERWORKS_TEMPLATE_OUT") is { } folder) workbook.SaveAs(Path.Combine(folder, name + ".xlsx"));
    }
}
