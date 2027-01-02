using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Registry;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Exports;

public sealed record ExportFile(string FileName, byte[] Content)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}

public interface IExportService
{
    Task<ExportFile> ConsumersAsync(ConsumerQuery query, bool includeBalance, CancellationToken token);
    /// <summary>The entries the filter keeps, each with the balance of the whole ledger up to it.</summary>
    Task<ExportFile> LedgerAsync(Guid consumerId, LedgerQuery query, CancellationToken token);
    Task<ExportFile> PaymentsAsync(DateOnly from, DateOnly to, CancellationToken token);
    Task<ExportFile> AgingAsync(DateOnly? asOf, CancellationToken token);
}

public sealed class ExportService(IUnitOfWorkService uow, IConsumerService consumers, ICashieringService cashiering, WaterWorks.Core.Aging.IAgingService aging, TimeProvider clock) : IExportService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int Cap = 20000;
    private string Stamp => LocalClock.Today(clock).ToString("yyyyMMdd");

    public async Task<ExportFile> ConsumersAsync(ConsumerQuery query, bool includeBalance, CancellationToken token)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (var page = 1; rows.Count < Cap; page++)
        {
            var result = await consumers.SearchAsync(query with { Page = page, PageSize = 100 }, includeBalance, token);
            rows.AddRange(result.Items.Select(c => (IReadOnlyList<object?>)[c.AccountNo, c.Name, c.Address, c.ClassificationName, c.BarangayName, c.ZoneName, c.RouteName, c.Sequence, c.State, c.MeterNo, c.Balance]));
            if (result.Items.Count < 100) break;
        }
        string[] headers = ["Account no.", "Name", "Address", "Classification", "Barangay", "Zone", "Route", "Sequence", "Status", "Meter no.", "Balance"];
        var keep = includeBalance ? headers.Length : headers.Length - 1;
        var data = rows.Select(r => (IReadOnlyList<object?>)r.Take(keep).ToList());
        return new ExportFile($"consumers-{Stamp}.xlsx", ListWorkbook.Create("Consumers", $"Consumers · {Stamp}", headers.Take(keep).ToList(), data));
    }

    public async Task<ExportFile> LedgerAsync(Guid consumerId, LedgerQuery query, CancellationToken token)
    {
        var c = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var all = db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == consumerId);
        var lines = await all.OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync(token);
        var kept = (await ConsumerService.Matching(all, query).Select(l => l.Id).ToListAsync(token)).ToHashSet();
        decimal running = 0;
        var rows = lines.Select(l => (Line: l, Balance: running += l.Debit - l.Credit)).Where(x => kept.Contains(x.Line.Id))
            .Select(x => (IReadOnlyList<object?>)[x.Line.EntryDate, x.Line.Kind.ToString(), x.Line.Description, x.Line.Reference, x.Line.Debit, x.Line.Credit, x.Balance]).ToList();
        return new ExportFile($"ledger-{c.AccountNo}-{Stamp}.xlsx",
            ListWorkbook.Create("Ledger", $"Ledger of {c.AccountNo} · {c.Name}", ["Date", "Kind", "Description", "Reference", "Charges", "Payments and credits", "Balance"], rows));
    }

    public async Task<ExportFile> AgingAsync(DateOnly? asOf, CancellationToken token)
    {
        var report = await aging.GetAsync(asOf, token);
        var rows = report.Rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.AccountNo, r.Name, r.Route }.Concat(r.Amounts.Cast<object?>()).Append(r.Total).ToList()).ToList();
        return new ExportFile($"aging-{report.AsOf:yyyyMMdd}.xlsx",
            ListWorkbook.Create("Aging", $"Receivables aging as of {report.AsOf:yyyy-MM-dd}", ["Account no.", "Consumer", "Route", .. report.Buckets, "Total"], rows));
    }

    public async Task<ExportFile> PaymentsAsync(DateOnly from, DateOnly to, CancellationToken token)
    {
        if (to < from) throw new RuleException("The end date can't be before the start date.");
        if (to.DayNumber - from.DayNumber > 366) throw new RuleException("Export at most one year at a time.");
        var rows = new List<IReadOnlyList<object?>>();
        for (var page = 1; rows.Count < Cap; page++)
        {
            var result = await cashiering.SearchPaymentsAsync(new PaymentQuery(From: from, To: to, Page: page, PageSize: 100), true, token);
            rows.AddRange(result.Items.Select(p => (IReadOnlyList<object?>)[p.TransactionDate, p.ReceiptNumber, p.AccountNo, p.ConsumerName, p.ChannelName, p.Amount, p.AdvanceAmount, p.Reference, p.PayorName, p.Status, p.ReceivedBy]));
            if (result.Items.Count < 100) break;
        }
        return new ExportFile($"payments-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx",
            ListWorkbook.Create("Payments", $"Payments {from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
                ["Date", "Receipt no.", "Account no.", "Consumer", "Channel", "Amount", "Advance", "Reference", "Payor", "Status", "Received by"], rows));
    }
}
