using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Import;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Import;

public class ConsumerImportTests
{
    private static ConsumerImportRow Row(int n, string name, string? account = null, string barangay = "Poblacion", string zone = "Zone 1", string route = "Route A",
        string classification = "Residential", string? meter = null, string? reading = null, string? balance = null, string? balanceDate = null, string? brand = null) =>
        new(n, account, name, "Purok 1", null, null, null, classification, barangay, zone, route, null, null, null, null,
            meter, brand, meter is null ? null : "1/2", reading ?? (meter is null ? null : "0"), null, balance, balanceDate);

    private static ConsumerImportRequest Request(IEnumerable<ConsumerImportRow> rows, bool create = true, bool skip = false, string? key = "k1", DateOnly? date = null) =>
        new(key, "consumers.xlsx", create, skip, date ?? new DateOnly(2026, 11, 30), rows.ToList());

    [Fact]
    public async Task APreview_SaysWhatALoadWouldDo_AndChangesNothing()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[]
        {
            Row(2, "Ana", meter: "M-1", reading: "100", balance: "1,250.50"),
            Row(3, "Ben", barangay: "San Jose", zone: "Zone 9", route: "Route Z", meter: "M-2", brand: "Itron"),
            Row(4, ""),
        };

        var preview = await l.Import.PreviewAsync(Request(rows), default);

        (preview.Total, preview.Valid, preview.Invalid).Should().Be((3, 2, 1));
        (preview.NewBarangays, preview.NewZones, preview.NewRoutes, preview.NewMeterBrands).Should().Be((2, 2, 2, 1));
        (preview.Meters, preview.OpeningBalances, preview.OpeningBalanceTotal).Should().Be((2, 1, 1250.50m));
        preview.Problems.First().Should().Match<ImportRowProblem>(p => p.Row == 4 && p.Errors.Contains("Name is required."));
        (await l.Db.Consumers.CountAsync()).Should().Be(0);
        (await l.Db.Barangays.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ALoad_CreatesConsumersMetersBalancesAndMissingStructure()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[]
        {
            Row(2, "Ana", meter: "M-1", reading: "100", balance: "1250.50"),
            Row(3, "Ben", meter: "M-2", reading: "0", balance: "-20", balanceDate: "2026-10-31", brand: "Itron"),
            Row(4, "Cora"),
        };

        var result = await l.Import.CommitAsync(Request(rows), default);

        (result.Imported, result.Skipped, result.Repeated).Should().Be((3, 0, false));
        (result.BarangaysCreated, result.ZonesCreated, result.RoutesCreated, result.MeterBrandsCreated).Should().Be((1, 1, 1, 1));
        (result.MetersCreated, result.OpeningBalances, result.OpeningBalanceTotal).Should().Be((2, 2, 1230.50m));

        var consumers = await l.Consumers.SearchAsync(new Core.Registry.ConsumerQuery(), includeBalance: true, default);
        consumers.Items.Select(c => (c.Name, c.AccountNo, c.Sequence, c.Balance)).Should().Equal(
            ("Ana", "000001", 1, 1250.50m), ("Ben", "000002", 2, -20m), ("Cora", "000003", 3, 0m));
        consumers.Items.First().MeterNo.Should().Be("M-1");

        var ben = consumers.Items.Single(c => c.Name == "Ben");
        (await l.Consumers.GetAsync(ben.Id, true, default)).Ledger!.Single().EntryDate.Should().Be(new DateOnly(2026, 10, 31));
        (await l.Db.LedgerEntries.FirstAsync(e => e.ConsumerId == consumers.Items[0].Id)).EntryDate.Should().Be(new DateOnly(2026, 11, 30), "the file's cut-over date");
        (await l.Db.Meters.Include(m => m.Brand).SingleAsync(m => m.MeterNo == "M-2")).Brand!.Name.Should().Be("Itron");
        (await l.Db.MeterAssignments.SingleAsync(a => a.Meter.MeterNo == "M-1")).InitialReading.Should().Be(100);
    }

    [Fact]
    public async Task TheSameKey_LoadsNothingTwice_AndAnswersLikeTheFirstTime()
    {
        await using var l = await Location.CreateAsync();
        var request = Request([Row(2, "Ana", meter: "M-1", balance: "10")]);

        var first = await l.Import.CommitAsync(request, default);
        var again = await l.Import.CommitAsync(request, default);

        again.Repeated.Should().BeTrue();
        again.BatchId.Should().Be(first.BatchId);
        again.Imported.Should().Be(first.Imported);
        (await l.Db.Consumers.CountAsync()).Should().Be(1);
        (await l.Db.LedgerEntries.CountAsync()).Should().Be(1);
        (await l.Db.ImportBatches.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AProblemRow_StopsTheLoad_UnlessTheCallerChoosesToSkipIt()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[] { Row(2, "Ana"), Row(3, "Ben", classification: "Industrial") };

        var strict = () => l.Import.CommitAsync(Request(rows), default);
        await strict.Should().ThrowAsync<RuleException>().WithMessage("1 row(s) have problems*");
        (await l.Db.Consumers.CountAsync()).Should().Be(0, "nothing is loaded when the load is refused");

        var lenient = await l.Import.CommitAsync(Request(rows, skip: true, key: "k2"), default);
        (lenient.Imported, lenient.Skipped).Should().Be((1, 1));
        lenient.Problems.Should().Contain(p => p.Row == 3 && p.Errors.Any(e => e.Contains("Unknown classification 'Industrial'")));
    }

    [Fact]
    public async Task StructureOnlyRowsThatAreSkipped_AreNotCreated()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[] { Row(2, "Ana"), Row(3, "", barangay: "Ghost Barangay", zone: "Ghost Zone", route: "Ghost Route") };

        await l.Import.CommitAsync(Request(rows, skip: true), default);

        (await l.Db.Barangays.Select(b => b.Name).ToListAsync()).Should().Equal("Poblacion");
    }

    [Fact]
    public async Task WithoutPermissionToCreateStructure_AnUnknownPlaceIsAnError()
    {
        await using var l = await Location.CreateAsync();
        await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");

        var preview = await l.Import.PreviewAsync(Request([Row(2, "Ana"), Row(3, "Ben", route: "Route B")], create: false), default);

        (preview.Valid, preview.Invalid).Should().Be((1, 1));
        preview.Problems.Should().ContainSingle().Which.Errors.Should().ContainSingle().Which.Should().Contain("Unknown route 'Route B'");
    }

    [Fact]
    public async Task ExistingPlaces_AreFoundByNameOrCode_WithoutCase()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");

        var preview = await l.Import.PreviewAsync(Request([Row(2, "Ana", barangay: "poblacion", zone: "ZONE1", route: "routea")], create: false), default);

        preview.Valid.Should().Be(1);
        preview.NewRoutes.Should().Be(0);
        route.Code.Should().Be("ROUTEA");
    }

    [Fact]
    public async Task Duplicates_InTheFileAndAgainstWhatExists_AreErrors()
    {
        await using var l = await Location.CreateAsync();
        await l.AddConsumerAsync("Existing", await l.AddRouteAsync(), "A-1");
        await l.Meters.SaveAsync(null, new Core.Registry.MeterRequest("M-9", null, null, null), default);
        var rows = new[]
        {
            Row(2, "One", account: "A-2", meter: "M-1"),
            Row(3, "Two", account: "a-2"),
            Row(4, "Three", account: "A-1"),
            Row(5, "Four", meter: "m-1"),
            Row(6, "Five", meter: "M-9"),
        };

        var preview = await l.Import.PreviewAsync(Request(rows), default);

        preview.Valid.Should().Be(1);
        preview.Problems.Select(p => p.Row).Should().Equal(3, 4, 5, 6);
        preview.Problems.SelectMany(p => p.Errors).Should().Contain(["Account number a-2 appears twice in the file.", "Account number A-1 already exists.", "Meter m-1 appears twice in the file.", "Meter M-9 already exists."]);
    }

    [Fact]
    public async Task BadNumbersAndDates_BecomeMessagesOnTheirRow()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[]
        {
            Row(2, "A", meter: "M-1", reading: "abc"),
            Row(3, "B", balance: "10.555"),
            Row(4, "C", balance: "10", balanceDate: "not a date"),
            Row(5, "D", balance: "100"),
        };

        var withoutDate = await l.Import.PreviewAsync(new ConsumerImportRequest("k", null, true, false, null, rows), default);
        var withDate = await l.Import.PreviewAsync(Request(rows), default);

        var errors = withDate.Problems.SelectMany(p => p.Errors).ToList();
        errors.Should().Contain(e => e.Contains("Initial reading 'abc'"));
        errors.Should().Contain(e => e.Contains("more than two decimals"));
        errors.Should().Contain(e => e.Contains("Balance date 'not a date'"));
        withDate.Valid.Should().Be(1);
        withoutDate.Problems.Single(p => p.Row == 5).Errors.Single().Should().Contain("needs a balance date");
    }

    [Fact]
    public async Task ADateSheetsCommonlyHave_IsUnderstood()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[] { Row(2, "A", balance: "5", balanceDate: "11/30/2026"), Row(3, "B", balance: "5", balanceDate: "30-Nov-2026"), Row(4, "C", balance: "5", balanceDate: "2026-11-30") };

        await l.Import.CommitAsync(Request(rows), default);

        (await l.Db.LedgerEntries.Select(e => e.EntryDate).Distinct().ToListAsync()).Should().Equal(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public async Task NewPlaces_GetUniqueCodes_AndAreSharedByTheRowsThatNameThem()
    {
        await using var l = await Location.CreateAsync();
        var rows = new[]
        {
            Row(2, "A", barangay: "San Jose", zone: "North", route: "R1"),
            Row(3, "B", barangay: "san jose", zone: "NORTH", route: "r1"),
            Row(4, "C", barangay: "San-Jose", zone: "North", route: "R1"),
        };

        var result = await l.Import.CommitAsync(Request(rows), default);

        (result.BarangaysCreated, result.RoutesCreated).Should().Be((2, 2));
        (await l.Db.Barangays.Select(b => b.Code).OrderBy(c => c).ToListAsync()).Should().Equal("SANJOSE", "SANJOSE2");
        (await l.Db.Consumers.CountAsync(c => c.Route.Name == "R1")).Should().Be(3);
    }

    [Fact]
    public async Task ARowWithoutAnAccountNumber_GetsOne_AfterThoseTheFileGave()
    {
        await using var l = await Location.CreateAsync();

        await l.Import.CommitAsync(Request([Row(2, "A", account: "OLD-1"), Row(3, "B")]), default);

        (await l.Db.Consumers.Select(c => c.AccountNo).OrderBy(a => a).ToListAsync()).Should().Equal("000001", "OLD-1");
    }

    [Fact]
    public async Task AnEmptyFile_OrANoValidRow_IsRefused()
    {
        await using var l = await Location.CreateAsync();

        var empty = () => l.Import.PreviewAsync(Request([]), default);
        var none = () => l.Import.CommitAsync(Request([Row(2, "")], skip: true), default);

        await empty.Should().ThrowAsync<RuleException>().WithMessage("The file has no rows.");
        await none.Should().ThrowAsync<RuleException>().WithMessage("There is no valid row*");
    }

    [Fact]
    public async Task ALoad_OfOneLocation_NeverTouchesAnother()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));

        await a.Import.CommitAsync(Request([Row(2, "Ana", account: "A-1", meter: "M-1")], key: "same-key"), default);
        // The same key and the same numbers in another location are a different load.
        var result = await b.Import.CommitAsync(Request([Row(2, "Bea", account: "A-1", meter: "M-1")], key: "same-key"), default);

        result.Repeated.Should().BeFalse();
        (await b.Db.Consumers.Select(c => c.Name).ToListAsync()).Should().Equal("Bea");
        (await a.Db.Consumers.Select(c => c.Name).ToListAsync()).Should().Equal("Ana");
    }
}
