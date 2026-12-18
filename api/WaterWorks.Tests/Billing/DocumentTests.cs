using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

public class DocumentTests
{
    private static BillDetail Bill(string state = "Posted", string name = "Ana Reyes", string? number = "B-00000001") => new(
        Guid.NewGuid(), number, state, "December 2026", Guid.NewGuid(), "000001", name, "Purok 1, Poblacion", "Residential", "Poblacion", "Zone 1", "Route A", "M-1",
        100m, 121m, 21m, new DateOnly(2026, 12, 3), "2026 tariff", new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28),
        378m, 100m, 478m, [], [new BillLineDto(BillLineKind.Water, "21 m³ × 18 (over 10 m³)", 21m, 18m, 378m), new BillLineDto(BillLineKind.PreviousBalance, "Previous balance", 1m, 100m, 100m)]);

    private static readonly BillDocumentOptions Options = new("JDA Water District", "Poblacion, Sample City · TIN 000-000-000", "Pay at the municipal office or any partner outlet.");

    [Fact]
    public void ABill_RendersAsAPdf_OnePagePerBill()
    {
        var one = BillPdf.Render([Bill()], Options);
        var three = BillPdf.Render([Bill(), Bill(name: "Ben Cruz", number: "B-00000002"), Bill(name: "Cora Diaz", number: "B-00000003")], Options);

        Encoding.ASCII.GetString(one, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(three, 0, 5).Should().Be("%PDF-");
        one.Length.Should().BeGreaterThan(1000);
        three.Length.Should().BeGreaterThan(one.Length, "more bills, more pages");
    }

    [Fact]
    public void ADraftAndABillWithoutHeaderOrFooter_StillRender()
    {
        var draft = BillPdf.Render([Bill(state: "Draft", number: null)], new BillDocumentOptions("Water Works", null, null));

        Encoding.ASCII.GetString(draft, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public void TheProofList_IsASpreadsheetOfBillsWithTotals_AndASheetOfExceptions()
    {
        var run = new RunSummary(Guid.NewGuid(), Guid.NewGuid(), "December 2026", BillRunScope.Zone, null, "Zone 1", DateTime.UtcNow, "Draft", 2, 0, 0, 1, 528m, 528m);
        BillListItem Row(string account, string name, decimal charges, string[] warnings) =>
            new(Guid.NewGuid(), null, Guid.NewGuid(), account, name, "Zone 1", "Route A", 100m, 121m, 21m, charges, 0m, charges, "Draft", warnings);
        var bytes = ProofListWorkbook.Create(run, [Row("000001", "Ana", 378m, []), Row("000002", "Ben", 150m, ["No use"])],
            [new ExceptionDto(Guid.NewGuid(), "000003", "Cora", "Route A", "NoReading", "No reading was entered.")]);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var bills = workbook.Worksheet("Bills");
        bills.Cell(1, 1).GetString().Should().Contain("December 2026").And.Contain("Zone 1");
        (bills.Cell(4, 2).GetString(), bills.Cell(4, 3).GetString(), bills.Cell(4, 9).GetDouble()).Should().Be(("000001", "Ana", 378d));
        bills.Cell(5, 13).GetString().Should().Be("No use");
        bills.Cell(6, 9).FormulaA1.Should().Be("SUM(I4:I5)");
        var exceptions = workbook.Worksheet("Exceptions");
        (exceptions.Cell(2, 2).GetString(), exceptions.Cell(2, 4).GetString()).Should().Be(("Cora", "NoReading"));
    }

    [Fact]
    public async Task TheBillHeaderAndFooter_AreSaved_Trimmed_AndNeedASetUpLocation()
    {
        await using var l = await Location.CreateAsync();
        var settings = new BillSettingsService(l.Db);
        (await settings.GetAsync(default)).Should().Be(new BillSettings(null, null));

        var saved = await settings.SaveAsync(new BillSettings("  Poblacion, Sample City  ", "  "), default);

        saved.Should().Be(new BillSettings("Poblacion, Sample City", null));
        (await settings.GetAsync(default)).Header.Should().Be("Poblacion, Sample City");

        var tooLong = () => settings.SaveAsync(new BillSettings(new string('x', 501), null), default);
        await tooLong.Should().ThrowAsync<RuleException>();

        await using var notSetUp = await Location.CreateAsync(new TestDatabase(), Guid.Parse("dddddddd-0000-0000-0000-00000000000d"), setUp: false);
        var early = () => new BillSettingsService(notSetUp.Db).SaveAsync(new BillSettings("x", null), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("Set up this location first.");
        NullLogger.Instance.Should().NotBeNull();
    }
}
