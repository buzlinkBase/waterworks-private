using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>Reports on who is billed and what the bills are made of.</summary>
public sealed partial class ReportService
{
    // ── Consumer list ──────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> ConsumerListAsync(ReportQuery q, CancellationToken token)
    {
        var found = db.Consumers.AsNoTracking();
        if (q.Status is not null)
        {
            if (!Enum.TryParse<ConsumerStatus>(q.Status, out var state)) throw new RuleException("That is not a consumer status.");
            found = found.Where(c => c.ConsumerState == state);
        }
        var people = await found
            .OrderBy(c => c.Route.Zone.Barangay.Name).ThenBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence)
            .Select(c => new
            {
                c.Id, c.AccountNo, c.Name, c.Address, c.ContactNo, c.Email, Classification = c.Classification.Name, Barangay = c.Route.Zone.Barangay.Name, Zone = c.Route.Zone.Name, Route = c.Route.Name, c.ConsumerState,
                MeterNo = db.MeterAssignments.Where(a => a.ConsumerId == c.Id && a.ToDate == null).Select(a => a.Meter.MeterNo).FirstOrDefault(),
            }).ToListAsync(token);
        var balances = await db.LedgerEntries.AsNoTracking().GroupBy(l => l.ConsumerId)
            .Select(g => new { g.Key, B = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Key, x => x.B, token);
        var rows = people.Select(p => (IReadOnlyList<object?>)[p.AccountNo, p.Name, p.Address ?? "", p.ContactNo ?? "", p.Email ?? "", p.Classification, p.Barangay, p.Zone, p.Route, p.MeterNo ?? "", p.ConsumerState.ToString(), balances.GetValueOrDefault(p.Id)]).ToList();
        return new ReportResult("consumer-list", "Consumer list", $"As of {LocalClock.Today(clock):yyyy-MM-dd} · {rows.Count} consumer{(rows.Count == 1 ? "" : "s")}{Only(q.Status)}",
            ["Account no.", "Consumer", "Address", "Contact no.", "Email", "Classification", "Barangay", "Zone", "Route", "Meter no.", "Status", "Balance"], rows, ["Total", "", "", "", "", "", "", "", "", "", "", Sum(rows, 11)])
        { Links = people.Select(p => Opens((0, ToConsumer(p.Id)), (1, ToConsumer(p.Id)), (11, ToReport("ledger", new ReportQuery(ConsumerId: p.Id))))).ToList() };
    }

    // ── Proof list ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Every bill of a month on one line, drafts too, in walking order, so the bills can be checked before they are posted.</summary>
    private async Task<ReportResult> ProofListAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        if (q.Status is not (null or DraftBills or PostedBills)) throw new RuleException("Bills are either Draft or Posted.");
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id
                && (q.Barangay == null || b.BarangayName == q.Barangay) && (q.Zone == null || b.ZoneName == q.Zone) && (q.Classification == null || b.Classification == q.Classification)
                && (q.Status == null || (b.BillState == BillStatus.Draft) == (q.Status == DraftBills)))
            .OrderBy(b => b.BarangayName).ThenBy(b => b.Consumer.Route.Zone.SortOrder).ThenBy(b => b.ZoneName).ThenBy(b => b.Consumer.Route.SortOrder).ThenBy(b => b.RouteName).ThenBy(b => b.Consumer.Sequence).ThenBy(b => b.AccountNo)
            .Select(b => new
            {
                b.Id, b.ConsumerId, b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.Consumption, b.CurrentCharges, b.PreviousBalance, b.TotalDue, b.BillNumber, b.BillState, b.Warnings,
                Lines = b.Lines.Select(l => new { l.Kind, l.Amount }).ToList(),
            }).ToListAsync(token);
        var rows = bills.Select(b =>
        {
            decimal Of(BillLineKind k) => b.Lines.Where(l => l.Kind == k).Sum(l => l.Amount);
            return (IReadOnlyList<object?>)[b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.RouteName, b.MeterNo ?? "", b.PreviousReading, b.CurrentReading, b.Consumption,
                Of(BillLineKind.Water), Of(BillLineKind.Surcharge), Of(BillLineKind.ConsumerCharge), -Of(BillLineKind.Discount) - Of(BillLineKind.EarlyPayment), Of(BillLineKind.Penalty),
                b.CurrentCharges, b.PreviousBalance, BillTotal.ToPay(b.TotalDue), BillTotal.AdvanceLeft(b.TotalDue), b.BillState.ToString(), b.BillNumber ?? "", b.Warnings ?? ""];
        }).ToList();
        IReadOnlyList<object?> totals = ["Total", "", "", "", "", "", null, null, .. Enumerable.Range(8, 10).Select(i => Sum(rows, i)), "", "", ""];
        var drafts = bills.Count(b => b.BillState == BillStatus.Draft);
        return new ReportResult("proof-list", "Proof list", $"{period.Name} · {rows.Count} bill{(rows.Count == 1 ? "" : "s")}, {drafts} still draft{Only(q.Barangay, q.Zone, q.Classification, q.Status)}",
            ["Account no.", "Consumer", "Classification", "Zone", "Route", "Meter no.", "Previous reading", "Present reading", "Consumption (m³)", "Water charge", "Surcharges", "Add-on charges", "Discounts and incentives", "Penalty",
                "Current charges", "Previous balance", "Total due", "Advance left", "Status", "Bill no.", "Check"], rows, totals)
        // A draft has no number yet, so the total opens the bill as well.
        { Links = bills.Select(b => Opens((0, ToConsumer(b.ConsumerId)), (1, ToConsumer(b.ConsumerId)), (16, ToBill(b.Id)), (19, ToBill(b.Id)))).ToList() };
    }

    // ── Discounts granted ──────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> DiscountsGrantedAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var lines = await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.Discount && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to)
            .OrderBy(l => l.Bill.BillDate).ThenBy(l => l.Bill.BillNumber).ThenBy(l => l.SortOrder)
            .Select(l => new { l.BillId, l.Bill.ConsumerId, l.Bill.BillDate, l.Bill.BillNumber, l.Bill.AccountNo, l.Bill.ConsumerName, l.Bill.Classification, l.Bill.Consumption, l.Description, l.Amount }).ToListAsync(token);
        var rows = lines.Select(l => (IReadOnlyList<object?>)[l.BillDate, l.BillNumber ?? "", l.AccountNo, l.ConsumerName, l.Classification, l.Consumption, l.Description, -l.Amount]).ToList();
        return new ReportResult("discounts", "Discounts granted", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · posted and released bills",
            ["Date", "Bill no.", "Account no.", "Consumer", "Classification", "Consumption (m³)", "Discount", "Amount"], rows, ["Total", "", "", "", "", null, "", Sum(rows, 7)])
        { Links = lines.Select(l => Opens((1, ToBill(l.BillId)), (2, ToConsumer(l.ConsumerId)), (3, ToConsumer(l.ConsumerId)))).ToList() };
    }

    // ── Surcharges and add-ons ─────────────────────────────────────────────────────────────────────

    /// <summary>The ending a bill adds to the name of a charge: "(12%)", "(21 m³ × 0.5)" or "(3 of 6)". The last two differ from bill to bill.</summary>
    [GeneratedRegex(@" \([\d.,]+(%| m³ × [\d.,]+| of \d+)\)$")]
    private static partial Regex Basis();
    private const string Exempt = " (exempt)";

    /// <summary>Charges added up by name. Narrowed to one charge, it lists the bills that carry it.</summary>
    private async Task<ReportResult> SurchargesAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var lines = await db.BillLines.AsNoTracking()
            .Where(l => (l.Kind == BillLineKind.Surcharge || l.Kind == BillLineKind.ConsumerCharge) && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to)
            .OrderBy(l => l.Bill.BillDate).ThenBy(l => l.Bill.BillNumber).ThenBy(l => l.SortOrder)
            .Select(l => new { l.Kind, l.Description, l.Amount, l.BillId, l.Bill.ConsumerId, l.Bill.BillDate, l.Bill.BillNumber, l.Bill.AccountNo, l.Bill.ConsumerName, l.Bill.Classification }).ToListAsync(token);
        var named = lines.Select(l =>
            {
                var exempt = l.Kind == BillLineKind.Surcharge && l.Description.EndsWith(Exempt, StringComparison.Ordinal);
                var name = exempt ? l.Description[..^Exempt.Length] : Basis().Replace(l.Description, "");
                return new { Type = l.Kind == BillLineKind.Surcharge ? "Surcharge" : "Add-on", l.Kind, Name = name, Exempt = exempt, l.Amount, l.BillId, Line = l };
            }).ToList();
        if (q.Charge is not null)
        {
            var listed = named.Where(l => l.Name == q.Charge && (q.Type is null || l.Type == q.Type) && (q.Status is null || l.Exempt == (q.Status == ExemptBills))).ToList();
            return new ReportResult("surcharges", "Surcharges and add-ons", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · posted and released bills{Only(q.Type, q.Charge, q.Status)}",
                ["Date", "Bill no.", "Account no.", "Consumer", "Classification", "Charge", "Amount"],
                listed.Select(l => (IReadOnlyList<object?>)[l.Line.BillDate, l.Line.BillNumber ?? "", l.Line.AccountNo, l.Line.ConsumerName, l.Line.Classification, l.Line.Description, l.Amount]).ToList(),
                ["Total", "", "", "", "", "", listed.Sum(l => l.Amount)])
            { Links = listed.Select(l => Opens((1, ToBill(l.BillId)), (2, ToConsumer(l.Line.ConsumerId)), (3, ToConsumer(l.Line.ConsumerId)))).ToList() };
        }
        var rows = named
            .GroupBy(l => (l.Kind, l.Name)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Name)
            .Select(g => (IReadOnlyList<object?>)[g.Key.Kind == BillLineKind.Surcharge ? "Surcharge" : "Add-on", g.Key.Name, g.Where(l => !l.Exempt).Select(l => l.BillId).Distinct().Count(),
                g.Where(l => l.Exempt).Select(l => l.BillId).Distinct().Count(), g.Sum(l => l.Amount)]).ToList();
        // One bill can carry several of these, so adding up the bills would count it more than once.
        return new ReportResult("surcharges", "Surcharges and add-ons", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · posted and released bills",
            ["Type", "Charge", "Bills charged", "Bills exempt", "Amount"], rows, ["Total", "", null, null, Sum(rows, 4)])
        {
            Links = rows.Select(r =>
            {
                ReportLink Lines(string? status) => ToReport("surcharges", new ReportQuery(From: from, To: to, Type: (string)r[0]!, Charge: (string)r[1]!, Status: status));
                return Opens((1, Lines(null)), (2, Lines(Charged)), (3, Lines(ExemptBills)), (4, Lines(null)));
            }).ToList(),
        };
    }
}
