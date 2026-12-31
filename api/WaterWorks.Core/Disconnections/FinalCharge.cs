using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Disconnections;

/// <summary>
/// The water used from the last billed reading up to the cut, charged when the service is cut. What the crew is shown
/// before confirming and what is posted both come from here, so they can't differ.
/// </summary>
/// <param name="From">Where the last bill stopped (or the meter started).</param>
/// <param name="LastReading">The highest reading known, billed or not: the reading at the cut can't be below it.</param>
/// <param name="Covered">Readings no bill has used yet. This charge takes their place.</param>
/// <param name="Computation">Null without a reading, without usage, or for a flat-rate consumer.</param>
public sealed record FinalCharge(MeterAssignment? Meter, bool NeedsReading, decimal From, decimal LastReading, IReadOnlyList<Reading> Covered, decimal Usage, BillComputation? Computation)
{
    public decimal Amount => Computation?.CurrentCharges ?? 0m;

    public static async Task<FinalCharge> WorkOutAsync(WaterWorksContext db, Consumer consumer, DateOnly on, decimal? reading, CancellationToken token)
    {
        if (reading is < 0) throw new RuleException("The reading can't be negative.");
        if (reading is { } r && decimal.Round(r, 3) != r) throw new RuleException("A reading can have at most three decimals.");

        var meter = await db.MeterAssignments.AsNoTracking().Include(a => a.Meter).FirstOrDefaultAsync(a => a.ConsumerId == consumer.Id && a.ToDate == null, token);
        if (meter is null || consumer.FlatRateAmount is > 0) return new FinalCharge(meter, false, 0m, 0m, [], 0m, null);

        var readings = await db.Readings.Where(x => x.MeterAssignmentId == meter.Id && x.CurrentReading != null
                && (x.ReadingState == ReadingStatus.Entered || x.ReadingState == ReadingStatus.Approved))
            .Select(x => new
            {
                Reading = x, LeftUnbilled = x.BillingPeriod.IsLocked && !x.BillingPeriod.CarryUnbilled,
                Billed = db.Bills.Any(b => b.ReadingId == x.Id && b.BillState != BillStatus.Draft) || db.BillCoveredMonths.Any(m => m.ReadingId == x.Id && m.Bill.BillState != BillStatus.Draft),
            }).ToListAsync(token);
        // A month that was locked without a bill was settled that way on purpose, so it is not charged now, unless its water was to go on the next bill.
        var covered = readings.Where(x => !x.Billed && !x.LeftUnbilled).Select(x => x.Reading).ToList();
        var from = readings.Where(x => x.Billed || x.LeftUnbilled).Select(x => x.Reading.CurrentReading!.Value)
            .Append(await CutReadings.LatestAsync(db, meter.Id, token) ?? 0m).Append(meter.InitialReading).Max();
        var last = covered.Select(x => x.CurrentReading!.Value).Append(from).Max();
        if (reading is not { } now) return new FinalCharge(meter, true, from, last, covered, 0m, null);

        if (now < last) throw new RuleException($"The reading can't be below the last one, {last:0.###}. If that one is wrong, reject it on the Readings page first.");
        var usage = now - from;
        if (usage == 0) return new FinalCharge(meter, true, from, last, covered, 0m, null);

        var key = new RatingKey(consumer.Id, consumer.ClassificationId, consumer.RouteId, consumer.ZoneId, consumer.BarangayId, meter.Meter.Size);
        var book = await RateBook.LoadAsync(db, on, token);
        var rate = book.TryResolve(key) ?? throw new RuleException("The last usage can't be charged. "
            + book.WhyNone(key, on, await db.Classifications.Where(c => c.Id == consumer.ClassificationId).Select(c => c.Name).FirstAsync(token)));
        // Monthly add-ons, installments and penalties belong to the monthly bill. VAT is on every charge for water.
        var vat = (await SurchargeBook.LoadAsync(db, token)).VatOnly().For(consumer, on);
        var discounts = (await DiscountBook.LoadAsync(db, [consumer.Id], token)).For(consumer.Id, on);
        return new FinalCharge(meter, true, from, last, covered, usage, BillCalculator.Compute(new BillInput(usage, rate.Method, rate.Tiers, 0m, discounts, Surcharges: vat)));
    }

    /// <summary>The readings this charge takes the place of are settled, and the draft bills made from them are removed. The caller saves.</summary>
    public async Task TakeBackCoveredAsync(WaterWorksContext db, Guid consumerId, string why, Guid? by, DateTime at, CancellationToken token)
    {
        foreach (var reading in Covered)
        {
            reading.ReadingState = ReadingStatus.Rejected;
            reading.RejectionReason = why;
            reading.ReviewedBy = by; reading.ReviewedAt = at;
        }
        var drafts = await db.Bills.Include(b => b.Lines).Where(b => b.ConsumerId == consumerId && b.BillState == BillStatus.Draft && b.ReadingId != null).ToListAsync(token);
        foreach (var draft in drafts) { db.BillLines.RemoveRange(draft.Lines); db.Bills.Remove(draft); }
    }

    /// <summary>How the amount was worked out, kept with the order.</summary>
    public string? Detail => Computation is null ? null : string.Join("; ", Computation.Lines.Select(l => $"{l.Description}: {l.Amount:N2}"));
}

/// <summary>Where a meter stood when its service was cut and the usage up to there was settled: later usage is counted from it.</summary>
public static class CutReadings
{
    private static IQueryable<DisconnectionOrder> Settled(WaterWorksContext db) =>
        db.DisconnectionOrders.AsNoTracking().Where(o => o.MeterAssignmentId != null && o.FinalReading != null && o.DisconnectedOn != null);

    public static async Task<decimal?> LatestAsync(WaterWorksContext db, Guid assignmentId, CancellationToken token) =>
        await Settled(db).Where(o => o.MeterAssignmentId == assignmentId).MaxAsync(o => o.FinalReading, token);

    /// <summary>The cuts up to and including a month (year * 12 + month), by meter assignment.</summary>
    public static async Task<Dictionary<Guid, decimal>> UpToAsync(WaterWorksContext db, IReadOnlyCollection<Guid> assignmentIds, int month, CancellationToken token) =>
        (await Settled(db).Where(o => assignmentIds.Contains(o.MeterAssignmentId!.Value) && o.DisconnectedOn!.Value.Year * 12 + o.DisconnectedOn!.Value.Month <= month)
            .Select(o => new { Assignment = o.MeterAssignmentId!.Value, Value = o.FinalReading!.Value }).ToListAsync(token))
        .GroupBy(o => o.Assignment).ToDictionary(g => g.Key, g => g.Max(o => o.Value));
}
