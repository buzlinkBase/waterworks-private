using ClosedXML.Excel;
using WaterWorks.Core.Exports;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Closure;

public class ExportTests
{
    private static ExportService Service(Location l) => new(l.Uow, l.Consumers, l.Cashiering, new WaterWorks.Core.Aging.AgingService(l.Uow, l.Time), l.Time);

    private static IXLWorksheet Open(ExportFile f) { using var s = new MemoryStream(f.Content); return new XLWorkbook(s).Worksheet(1); }

    [Fact]
    public async Task TheConsumerList_ExportsEveryMatch_AndBalanceOnlyWhenAllowed()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana Cruz", route);
        var b = await l.AddConsumerAsync("=cmd|'/c calc'!A1", route);
        await l.Consumers.AddOpeningBalanceAsync(b.Id, new OpeningBalanceRequest(new DateOnly(2026, 12, 1), 250m, null), default);

        var withMoney = Open(await Service(l).ConsumersAsync(new ConsumerQuery(), true, default));
        withMoney.Cell(3, 11).GetString().Should().Be("Balance");
        withMoney.LastRowUsed()!.RowNumber().Should().Be(5);
        var evil = withMoney.CellsUsed().First(c => c.GetString().Contains("calc"));
        evil.DataType.Should().Be(XLDataType.Text);
        evil.HasFormula.Should().BeFalse();

        var without = Open(await Service(l).ConsumersAsync(new ConsumerQuery(), false, default));
        without.Cell(3, 11).IsEmpty().Should().BeTrue();
    }

    [Fact]
    public async Task TheLedger_ExportsWithARunningBalance()
    {
        await using var l = await Location.CreateAsync();
        var c = await l.AddConsumerAsync("Ana Cruz", await l.AddRouteAsync());
        await l.Consumers.AddOpeningBalanceAsync(c.Id, new OpeningBalanceRequest(new DateOnly(2026, 12, 1), 250m, null), default);
        var sheet = Open(await Service(l).LedgerAsync(c.Id, new LedgerQuery(), default));
        sheet.Cell(4, 7).GetDouble().Should().Be(250);

        l.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = c.Id, EntryDate = new DateOnly(2026, 12, 5), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 50m });
        await l.Db.SaveChangesAsync();
        var payments = Open(await Service(l).LedgerAsync(c.Id, new LedgerQuery(Kind: LedgerEntryKind.Payment), default));
        payments.LastRowUsed()!.RowNumber().Should().Be(4, "only the payment is kept");
        payments.Cell(4, 7).GetDouble().Should().Be(200, "the balance is still that of the whole ledger");
    }
}
