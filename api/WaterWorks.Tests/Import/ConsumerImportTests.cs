using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Import;
using WaterWorks.Core.Registry;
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
            ("Ana", "000001", 10, 1250.50m), ("Ben", "000002", 20, -20m), ("Cora", "000003", 30, 0m));
        consumers.Items.First().MeterNo.Should().Be("M-1");

        var ben = consumers.Items.Single(c => c.Name == "Ben");
        (await l.Consumers.LedgerAsync(ben.Id, new LedgerQuery(), default)).Items.Single().EntryDate.Should().Be(new DateOnly(2026, 10, 31));
        (await l.Db.LedgerEntries.FirstAsync(e => e.ConsumerId == consumers.Items[0].Id)).EntryDate.Should().Be(new DateOnly(2026, 11, 30), "the file's cut-over date");
        (await l.Db.Meters.Include(m => m.Brand).SingleAsync(m => m.MeterNo == "M-2")).Brand!.Name.Should().Be("Itron");
        (await l.Db.MeterAssignments.SingleAsync(a => a.Meter.MeterNo == "M-1")).InitialReading.Should().Be(100);
    }

    [Fact]
    public async Task AnEmailThatIsNotOne_IsLeftBlank_AndTheRowStillLoads()
    {
        await using var l = await Location.CreateAsync();
        var request = Request([Row(2, "Ana") with { Email = " ana@example.com " }, Row(3, "Ben") with { Email = "N/A" }]);

        (await l.Import.PreviewAsync(request, default)).Problems.Should().ContainSingle(p => p.Row == 3 && p.Errors.Count == 0)
            .Which.Warnings.Should().Contain("Email 'N/A' is not valid, so it is left blank.");
        await l.Import.CommitAsync(request, default);

        (await l.Db.Consumers.OrderBy(c => c.Name).Select(c => c.Email).ToListAsync()).Should().Equal("ana@example.com", null);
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
        var rows = new[] { Row(2, "Ana"), Row(3, "Ben", classification: "Bulk") };

        var strict = () => l.Import.CommitAsync(Request(rows), default);
        await strict.Should().ThrowAsync<RuleException>().WithMessage("1 row(s) have problems*");
        (await l.Db.Consumers.CountAsync()).Should().Be(0, "nothing is loaded when the load is refused");

        var lenient = await l.Import.CommitAsync(Request(rows, skip: true, key: "k2"), default);
        (lenient.Imported, lenient.Skipped).Should().Be((1, 1));
        lenient.Problems.Should().Contain(p => p.Row == 3 && p.Errors.Any(e => e.Contains("Unknown classification 'Bulk'")));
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
        errors.Should().Contain(e => e.Contains("Last reading 'abc'"));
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

    private static ConsumerImportRow Only(int n, string account, string? meter = null, string? reading = null, string? balance = null, string? name = null) =>
        new(n, account, name, null, null, null, null, null, null, null, null, null, null, null, null, meter, null, null, reading, null, balance, null);

    private static ConsumerImportRequest Meters(string key, params ConsumerImportRow[] rows) => Request(rows, key: key) with { Mode = ConsumerImportMode.Meters };
    private static ConsumerImportRequest Balances(string key, params ConsumerImportRow[] rows) => Request(rows, key: key) with { Mode = ConsumerImportMode.Balances };

    [Fact]
    public async Task ExistingAccounts_TakeAMeterAndLastReading_ThenABalance_AndNothingElse()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana", await l.AddRouteAsync(), "A-1");
        var row = Only(2, "a-1", "M-1", "100", "250", name: "Somebody Else");

        var meters = await l.Import.CommitAsync(Meters("k1", row), default);
        var balances = await l.Import.CommitAsync(Balances("k2", row), default);

        (meters.Imported, meters.Updated, meters.MetersCreated, meters.OpeningBalances).Should().Be((1, 1, 1, 0));
        (balances.Imported, balances.Updated, balances.MetersCreated, balances.OpeningBalances).Should().Be((1, 1, 0, 1));
        var after = await l.Consumers.GetAsync(ana.Id, true, default);
        (after.Name, after.Balance, after.Meters.Single().InitialReading).Should().Be(("Ana", 250m, 100m));
        (await l.Db.Consumers.CountAsync()).Should().Be(1);
        (await l.Db.ImportBatches.OrderBy(b => b.Key).Select(b => b.Kind).ToListAsync()).Should().Equal(ImportKinds.ConsumerMeters, ImportKinds.ConsumerBalances);
    }

    [Fact]
    public async Task ALastReading_IsCorrected_WhileNoReadingWasEntered()
    {
        await using var l = await Location.CreateAsync();
        await l.Import.CommitAsync(Request([Row(2, "Ana", account: "A-1", meter: "M-1", reading: "100")]), default);

        await l.Import.CommitAsync(Meters("k2", Only(2, "A-1", reading: "150")), default);

        (await l.Db.MeterAssignments.SingleAsync()).InitialReading.Should().Be(150);
    }

    [Fact]
    public async Task ALastReading_StaysOnceACutWasBilledFromIt()
    {
        await using var l = await Location.CreateAsync();
        await l.Import.CommitAsync(Request([Row(2, "Ana", account: "A-1", meter: "M-1", reading: "100")]), default);
        var assignment = await l.Db.MeterAssignments.SingleAsync();
        l.Db.DisconnectionOrders.Add(new DisconnectionOrder { OrderNumber = "WO-1", ConsumerId = assignment.ConsumerId, MeterAssignmentId = assignment.Id, FinalReading = 120, DisconnectedOn = new DateOnly(2026, 12, 1) });
        await l.Db.SaveChangesAsync();

        var preview = await l.Import.PreviewAsync(Meters("k2", Only(2, "A-1", reading: "150")), default);

        preview.Problems.Single().Errors.Single().Should().Contain("can't be changed");
    }

    [Theory]
    [InlineData("Applicant"), InlineData("3"), InlineData("Gone")]
    public async Task AStatusTheTemplateDoesNotOffer_IsAnError(string state)
    {
        await using var l = await Location.CreateAsync();
        var preview = await l.Import.PreviewAsync(Request([Row(2, "Ana") with { State = state }, Row(3, "Ben") with { State = "disconnected" }]), default);
        preview.Valid.Should().Be(1);
        preview.Problems.Single(p => p.Errors.Count > 0).Errors.Single().Should().Contain("is not Active, Disconnected or Closed");
    }

    [Fact]
    public async Task ExistingAccounts_RefuseASecondBalance_AnotherMeter_AndAnAccountNobodyHas()
    {
        await using var l = await Location.CreateAsync();
        await l.Import.CommitAsync(Request([Row(2, "Ana", account: "A-1", meter: "M-1", balance: "10"), Row(3, "Ben", account: "A-2")]), default);

        var balances = await l.Import.PreviewAsync(Balances("k2", Only(2, "A-1", balance: "20"), Only(3, "A-9", balance: "5"), Only(4, "", balance: "5")), default);
        var meters = await l.Import.PreviewAsync(Meters("k3", Only(2, "A-1", "M-2", "5"), Only(3, "A-2", reading: "7")), default);
        var details = await l.Import.PreviewAsync(Request([Row(2, "Ana", account: "A-1")], key: "k4"), default);

        balances.Valid.Should().Be(0);
        balances.Problems.Single(p => p.Row == 2).Errors.Should().Contain(e => e.Contains("already has an opening balance"));
        balances.Problems.Single(p => p.Row == 3).Errors.Should().Contain(e => e.Contains("does not exist"));
        balances.Problems.Single(p => p.Row == 4).Errors.Should().Equal("Account number is required.");
        meters.Problems.Single(p => p.Row == 2).Errors.Should().Contain(e => e.Contains("has meter M-1"));
        meters.Problems.Single(p => p.Row == 3).Errors.Should().Contain(e => e.Contains("give the meter number"));
        details.Problems.Single().Errors.Should().Contain(e => e.Contains("already exists"));
    }

    [Fact]
    public async Task RowsNobodyFilledIn_AreCounted_NotReported()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana", route, "A-1");
        await l.AddConsumerAsync("Ben", route, "A-2");

        var result = await l.Import.CommitAsync(Meters("k1", Only(2, "A-1", name: "Ana"), Only(3, "A-2", "M-2", "8", name: "Ben")), default);
        var balances = await l.Import.PreviewAsync(Balances("k2", Only(2, "A-1", name: "Ana")), default);

        (result.Imported, result.Unchanged, result.Problems.Count).Should().Be((1, 1, 0));
        (balances.Valid, balances.Invalid, balances.Unchanged).Should().Be((0, 0, 1));
    }

    [Fact]
    public async Task TheMeterAndBalanceTemplates_ListTheAccountsStillWithoutOne()
    {
        await using var l = await Location.CreateAsync();
        await l.Import.CommitAsync(Request([Row(2, "Ana", account: "A-1", meter: "M-1"), Row(3, "Ben", account: "A-2", balance: "10"),
            Row(4, "Cora", account: "A-3") with { State = "Closed" }, Row(5, "Dan", account: "A-4") with { FlatRate = "150" }]), default);

        async Task<string[]> Accounts(ConsumerImportMode mode, string kind)
        {
            using var workbook = new XLWorkbook(new MemoryStream(await l.Import.TemplateAsync(mode, default)));
            TemplateCopy.Keep(workbook, kind);
            var sheet = workbook.Worksheet(1);
            sheet.Row(1).CellsUsed().Select(c => c.GetString()).Should().Equal(ConsumerImportService.TemplateHeaders(mode));
            return sheet.RowsUsed().Skip(1).Select(r => r.Cell(1).GetString() + " " + r.Cell(2).GetString()).ToArray();
        }

        (await Accounts(ConsumerImportMode.Meters, ImportKinds.ConsumerMeters)).Should().Equal("A-2 Ben");
        (await Accounts(ConsumerImportMode.Balances, ImportKinds.ConsumerBalances)).Should().Equal("A-1 Ana", "A-3 Cora", "A-4 Dan");
    }

    [Fact]
    public async Task NotesExemptionsAndFlatRate_AreLoaded()
    {
        await using var l = await Location.CreateAsync();

        await l.Import.CommitAsync(Request([Row(2, "Ana") with { Notes = "Blue gate", PenaltyExempt = "Yes", VatExempt = "Yes", FlatRate = "150" }]), default);
        var bad = await l.Import.PreviewAsync(Request([Row(2, "Ben") with { PenaltyExempt = "maybe", VatExempt = "maybe", FlatRate = "-1" }], key: "k2"), default);

        var ana = await l.Db.Consumers.SingleAsync();
        (ana.Notes, ana.PenaltyExempt, ana.VatExempt, ana.FlatRateAmount).Should().Be(("Blue gate", true, true, 150m));
        bad.Problems.Single().Errors.Should().HaveCount(3);
    }

    [Fact]
    public async Task AClosedAccount_LoadsWithItsMeterAlreadyOff()
    {
        await using var l = await Location.CreateAsync();

        await l.Import.CommitAsync(Request([Row(2, "Ana", meter: "M-1", reading: "40") with { State = "Closed" }]), default);

        var assignment = await l.Db.MeterAssignments.Include(a => a.Meter).SingleAsync();
        (assignment.ToDate, assignment.FinalReading, assignment.Meter.MeterState).Should().Be((assignment.FromDate, 40m, MeterStatus.Removed));
    }

    [Fact]
    public async Task AutomaticNumbers_StepOverThoseTheFileGives()
    {
        await using var l = await Location.CreateAsync();

        await l.Import.CommitAsync(Request([Row(2, "A"), Row(3, "B", account: "000001")]), default);

        (await l.Db.Consumers.Select(c => c.AccountNo).OrderBy(a => a).ToListAsync()).Should().Equal("000001", "000002");
    }

    [Fact]
    public async Task TheTemplate_OffersTheSetupAsDropdowns()
    {
        await using var l = await Location.CreateAsync();
        await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");

        using var workbook = new XLWorkbook(new MemoryStream(await l.Import.TemplateAsync(ConsumerImportMode.Details, default)));
        var sheet = workbook.Worksheet(1);

        sheet.Row(1).CellsUsed().Select(c => c.GetString()).Should().Equal(ConsumerImportService.TemplateHeaders(ConsumerImportMode.Details));
        sheet.LastRowUsed()!.RowNumber().Should().Be(1, "an example row would be imported");
        sheet.DataValidations.Select(v => sheet.Cell(1, v.Ranges.First().FirstColumn().ColumnNumber()).GetString())
            .Should().BeEquivalentTo("Classification", "Status", "Penalty exempt", "VAT exempt", "Barangay", "Zone", "Route");
        var lists = workbook.Worksheet("Lists");
        (lists.Cell("E1").GetString(), lists.Cell("G1").GetString(), lists.Cell("H1").GetString(), lists.Cell("I1").GetString())
            .Should().Be(("Poblacion", "Zone 1", "Poblacion|Zone 1", "Route A"));

        TemplateCopy.Keep(workbook, ImportKinds.Consumers);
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
