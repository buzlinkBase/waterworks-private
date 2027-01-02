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
    private static BillDetail Bill(string state = "Posted", string name = "Ana Reyes", string? number = "B-00000001", decimal previousBalance = 100m,
        IReadOnlyList<BillLineDto>? extra = null, bool withPrevious = true)
    {
        var lines = new List<BillLineDto> { new(BillLineKind.Water, "21 m³ × 18 (over 10 m³)", 21m, 18m, 378m) };
        lines.AddRange(extra ?? []);
        var current = lines.Sum(l => l.Amount);
        return new BillDetail(
            Guid.NewGuid(), number, state, "December 2026", Guid.NewGuid(), "000001", name, "Purok 1, Poblacion", "Residential", "Poblacion", "Zone 1", "Route A", "M-1",
            100m, 121m, 21m, new DateOnly(2026, 12, 3), "2026 tariff", new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28),
            current, previousBalance, current + previousBalance, [], [.. lines, new BillLineDto(BillLineKind.PreviousBalance, "Previous balance", 1m, previousBalance, previousBalance)],
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31),
            withPrevious ? new PreviousBillInfo(new DateOnly(2026, 11, 8), new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 90m, 100m, 10m) : null);
    }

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
    public void ABill_NamesWhoReceivesIt_OnlyWhenSomeoneDoes()
    {
        byte[] With(string? careOf) => BillPdf.Render([Bill() with { CareOf = careOf }], Options);

        var (none, blank, named, longest) = (With(null), With(" "), With("Jordz"), With(string.Join(' ', Enumerable.Repeat("Maximiliano", 17))[..200]));

        foreach (var pdf in new[] { none, blank, named, longest }) Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        blank.Length.Should().BeCloseTo(none.Length, 20, "a blank one adds no line");
        named.Length.Should().BeGreaterThan(none.Length + 20);
    }

    [Fact]
    public void AStatement_WithAddOnsPenaltyAndDiscount_PreviousBillOrNone_AndACredit_Renders()
    {
        BillLineDto[] extra =
        [
            new(BillLineKind.Surcharge, "E-VAT (12%)", 1m, 12m, 45.36m),
            new(BillLineKind.ConsumerCharge, "Installment (2 of 6)", 1m, 100m, 100m),
            new(BillLineKind.Penalty, "Penalty 5% on B-00000000", 1m, 5m, 5m),
            new(BillLineKind.Discount, "Senior citizen discount (5%)", 1m, 5m, -18.90m),
        ];
        var full = BillPdf.Render([Bill(extra: extra)], Options with { Notice = "For proof of payment email billing@example.com" });
        var first = BillPdf.Render([Bill(previousBalance: 0m, withPrevious: false)], Options);
        var credit = BillPdf.Render([Bill(previousBalance: -50m)], Options);

        foreach (var pdf in new[] { full, first, credit }) Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        full.Length.Should().BeGreaterThan(first.Length, "more lines, more content");
    }

    [Fact]
    public void AStatement_ListsTheEarlyPaymentDiscount_InsideTheAdvance()
    {
        var bill = Bill(previousBalance: -50m);
        var with = BillPdf.Render([bill with { Remarks = new BillRemarks(0m, null, 0m, null, 19.10m, "November 2026") }], Options);

        Encoding.ASCII.GetString(with, 0, 5).Should().Be("%PDF-");
        with.Length.Should().BeGreaterThan(BillPdf.Render([bill], Options).Length);
    }

    [Theory]
    [InlineData(100, 100, 0, 0, 0, 478)]  // owes from before
    [InlineData(0, 0, 0, 0, 0, 378)]
    [InlineData(-50, 0, 50, 50, 0, 328)]  // the advance pays part of the bill
    [InlineData(-378, 0, 378, 378, 0, 0)]
    [InlineData(-622, 0, 622, 378, 244, 0)] // and the rest waits for the next one
    public void AStatement_ShowsTheAdvance_WhatTheBillUsedAndWhatIsLeft(int previous, int unpaid, int before, int applied, int left, int toPay)
    {
        var bill = Bill(previousBalance: previous);

        (bill.UnpaidBefore, bill.AdvanceBefore, bill.AdvanceApplied, bill.AdvanceLeft, bill.AmountToPay).Should().Be((unpaid, before, applied, left, toPay));
        foreach (var options in new[] { Options, Options with { Footer = null } }) Encoding.ASCII.GetString(BillPdf.Render([bill], options), 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public async Task TheStatementNotice_IsSaved_Trimmed_AndKeptApartFromHeaderAndFooter()
    {
        await using var l = await Location.CreateAsync();
        var settings = new BillSettingsService(l.Uow);

        var saved = await settings.SaveAsync(new BillSettings("Header", null, "  For proof of payment email us.  "), default);
        var cleared = await settings.SaveAsync(new BillSettings("Header", null, "  "), default);

        saved.Notice.Should().Be("For proof of payment email us.");
        cleared.Notice.Should().BeNull();
        (await settings.GetAsync(default)).Notice.Should().BeNull();
    }

    [Fact]
    public void ThePreview_IsAPicture_ThatChangesWithTheLines_EvenWhenTheyAreEmpty()
    {
        var today = new DateOnly(2027, 1, 31);
        var empty = BillPdf.RenderPreview(new BillDocumentOptions("Water Works", null, null), today);
        var filled = BillPdf.RenderPreview(Options with { Notice = "For proof of payment email us." }, today);

        foreach (var picture in new[] { empty, filled }) picture[1..4].Should().Equal("PNG"u8.ToArray());
        filled.Should().NotEqual(empty);
        // Set WATERWORKS_PDF_DIR to keep the picture and look at it.
        if (Environment.GetEnvironmentVariable("WATERWORKS_PDF_DIR") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, "bill-preview.png"), filled);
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
        bills.Cell(5, 14).GetString().Should().Be("No use");
        (bills.Cell(3, 12).GetString(), bills.Cell(6, 12).FormulaA1).Should().Be(("Advance left", "SUM(L4:L5)"));
        bills.Cell(6, 9).FormulaA1.Should().Be("SUM(I4:I5)");
        var exceptions = workbook.Worksheet("Exceptions");
        (exceptions.Cell(2, 2).GetString(), exceptions.Cell(2, 4).GetString()).Should().Be(("Cora", "NoReading"));
    }

    [Fact]
    public async Task TheBillHeaderAndFooter_AreSaved_Trimmed_AndNeedASetUpLocation()
    {
        await using var l = await Location.CreateAsync();
        var settings = new BillSettingsService(l.Uow);
        (await settings.GetAsync(default)).Should().Be(new BillSettings(null, null));

        var saved = await settings.SaveAsync(new BillSettings("  Poblacion, Sample City  ", "  "), default);

        saved.Should().Be(new BillSettings("Poblacion, Sample City", null));
        (await settings.GetAsync(default)).Header.Should().Be("Poblacion, Sample City");

        var tooLong = () => settings.SaveAsync(new BillSettings(new string('x', 501), null), default);
        await tooLong.Should().ThrowAsync<RuleException>();

        await using var notSetUp = await Location.CreateAsync(new TestDatabase(), Guid.Parse("dddddddd-0000-0000-0000-00000000000d"), setUp: false);
        var early = () => new BillSettingsService(notSetUp.Uow).SaveAsync(new BillSettings("x", null), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("Set up this location first.");
        NullLogger.Instance.Should().NotBeNull();
    }
}
