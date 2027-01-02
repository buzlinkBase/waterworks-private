using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

public interface IBillRunService
{
    /// <summary>Works out the bills of a period and scope as drafts, and lists who could not be billed. Safe to repeat until posted.</summary>
    Task<RunSummary> GenerateAsync(GenerateRequest request, CancellationToken token);

    Task<IReadOnlyList<RunSummary>> ListRunsAsync(Guid? periodId, CancellationToken token);
    Task<RunSummary> GetRunAsync(Guid runId, CancellationToken token);
    Task<PagedResult<BillListItem>> GetBillsAsync(Guid runId, BillQuery query, CancellationToken token);
    Task<IReadOnlyList<ExceptionDto>> GetExceptionsAsync(Guid runId, CancellationToken token);
    Task<BillDetail> GetBillAsync(Guid billId, CancellationToken token);

    /// <summary>Every bill of a run with its lines, in delivery order (route and reading sequence), for printing.</summary>
    Task<IReadOnlyList<BillDetail>> GetRunBillDetailsAsync(Guid runId, CancellationToken token);

    /// <summary>Makes the drafts final: numbers them, writes the ledger, fixes the rates they used. All or nothing.</summary>
    Task<PostResult> PostAsync(Guid runId, CancellationToken token);

    /// <summary>Hands the posted bills out.</summary>
    Task<ReleaseResult> ReleaseAsync(Guid runId, CancellationToken token);

    /// <summary>
    /// Takes a run back so the period can be billed again. Posted bills are cancelled in the ledger by an opposite
    /// entry; bills that were paid, corrected, contested or followed by another bill stay as they are.
    /// </summary>
    Task<RemoveRunResult> RemoveAsync(Guid runId, RemoveRunRequest request, CancellationToken token);

    /// <summary>
    /// Takes one bill back, by the same rules as a whole run. The run stays, even without bills, so making its bills
    /// again bills this consumer anew.
    /// </summary>
    Task<RunSummary> RemoveBillAsync(Guid billId, RemoveRunRequest request, CancellationToken token);

    Task<IReadOnlyList<BoardZoneRow>> GetBoardAsync(Guid periodId, CancellationToken token);
    Task<IReadOnlyList<UsageRow>> GetUsageAsync(CancellationToken token);
}

public sealed class BillRunService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock) : IBillRunService
{
    private readonly WaterWorksContext db = uow.Context;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => LocalClock.Today(clock);

    // ── Generate ───────────────────────────────────────────────────────────────────────────────────

    public async Task<RunSummary> GenerateAsync(GenerateRequest request, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.BillingPeriodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked. Unlock it to make bills.");
        await CheckScopeAsync(request.Scope, request.ScopeId, token);

        var run = await db.BillRuns.FirstOrDefaultAsync(r => r.BillingPeriodId == period.Id && r.Scope == request.Scope && r.ScopeId == request.ScopeId, token);
        if (run is null)
        {
            run = new BillRun { Id = Guid.CreateVersion7(), BillingPeriodId = period.Id, Scope = request.Scope, ScopeId = request.ScopeId };
            db.BillRuns.Add(run);
        }
        run.GeneratedAt = Now;
        run.GeneratedBy = user.UserId;

        var consumers = await InScope(db.Consumers.AsNoTracking(), request.Scope, request.ScopeId)
            .Where(c => c.ConsumerState == ConsumerStatus.Active)
            .Include(c => c.Classification).Include(c => c.Route).ThenInclude(r => r.Zone).ThenInclude(z => z.Barangay)
            .OrderBy(c => c.Route.Zone.Barangay.Name).ThenBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence).ThenBy(c => c.AccountNo)
            .ToListAsync(token);
        var ids = consumers.Select(c => c.Id).ToList();
        var zoneIds = consumers.Select(c => c.ZoneId).Distinct().ToList();

        var schedules = await db.ReadingSchedules.AsNoTracking().Where(s => s.BillingPeriodId == period.Id && zoneIds.Contains(s.ZoneId)).ToDictionaryAsync(s => s.ZoneId, token);
        var readings = await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == period.Id && ids.Contains(r.ConsumerId)).ToDictionaryAsync(r => r.ConsumerId, token);
        var assignments = (await db.MeterAssignments.AsNoTracking().Include(a => a.Meter).Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null).ToListAsync(token))
            .GroupBy(a => a.ConsumerId).ToDictionary(g => g.Key, g => g.First());
        var existing = (await db.Bills.Include(b => b.Lines).Include(b => b.CoveredMonths).Where(b => b.BillingPeriodId == period.Id && ids.Contains(b.ConsumerId)).ToListAsync(token))
            .ToDictionary(b => b.ConsumerId);
        var balances = await BalancesAsync(ids, token);
        var discounts = await DiscountBook.LoadAsync(db, ids, token);
        var surcharges = await Surcharges.SurchargeBook.LoadAsync(db, token);
        var consumerCharges = await ConsumerCharges.ConsumerChargeBook.LoadAsync(db, ids, token);
        var penalties = await PenaltyBook.LoadAsync(db, ids, schedules.Count == 0 ? DateOnly.MinValue : schedules.Values.Max(s => s.BillDate), token);

        var early = await EarlyPaymentBook.LoadAsync(db, ids, token);
        var catchUp = await CatchUpBook.LoadAsync(db, period, ids, assignments.Values.Select(a => a.Id).ToList(), token);

        // Last time's exceptions are replaced by this time's.
        db.BillExceptions.RemoveRange(await db.BillExceptions.Where(e => e.BillRunId == run.Id).ToListAsync(token));

        var books = new Dictionary<DateOnly, RateBook>();
        foreach (var c in consumers)
        {
            existing.TryGetValue(c.Id, out var bill);
            if (bill is { BillState: not BillStatus.Draft }) continue; // already posted: final, and not a problem of this run

            // A later bill already charged this month: nothing is left to bill.
            if (catchUp.IsOnLaterBill(c.Id)) { if (bill is not null) RemoveDraft(bill); continue; }

            if (c.FlatRateAmount is > 0)
            {
                if (!schedules.TryGetValue(c.ZoneId, out var flatSchedule))
                {
                    if (bill is not null) RemoveDraft(bill);
                    db.BillExceptions.Add(new BillException { BillRunId = run.Id, ConsumerId = c.Id, AccountNo = c.AccountNo, ConsumerName = c.Name, RouteName = c.Route.Name,
                        Kind = BillExceptionKind.NoSchedule, Message = $"Zone {c.Route.Zone.Name} has no schedule for this period." });
                    continue;
                }
                var flatPlan = catchUp.ForFlat(c.Id);
                var flatPrevious = balances.GetValueOrDefault(c.Id);
                var flat = BillCalculator.Compute(new BillInput(0, RateMethod.WholeUsageBracket, [], flatPrevious, discounts.For(c.Id, flatSchedule.BillDate),
                    c.PenaltyExempt ? null : penalties.For(c.Id, flatSchedule.BillDate, c.ClassificationId), c.FlatRateAmount, surcharges.For(c, flatSchedule.BillDate), consumerCharges.For(c.Id, flatSchedule.BillDate), early.For(c.Id, flatSchedule.BillDate, c.ClassificationId), flatPlan?.Parts));
                if (bill is null) { bill = new Bill { Id = Guid.CreateVersion7(), ConsumerId = c.Id, BillingPeriodId = period.Id }; db.Bills.Add(bill); }
                else ClearLines(bill);
                FillFlat(bill, run.Id, c, flatSchedule, flat, Warnings(null, flatPrevious, discounts.EndsSoon(c.Id, flatSchedule.BillDate), flat.Lines.Any(l => l.Kind == BillLineKind.Penalty), flatPlan));
                db.BillLines.AddRange(LinesOf(bill.Id, flat));
                db.BillCoveredMonths.AddRange(CoveredBy(bill, flatPlan));
                continue;
            }

            var diagnosis = Diagnose(c, readings, schedules, assignments);
            var problem = diagnosis.Problem;
            ResolvedRate? rate = null;
            if (problem is null)
            {
                var date = diagnosis.Schedule!.BillDate;
                if (!books.TryGetValue(date, out var book)) books[date] = book = await RateBook.LoadAsync(db, date, token);
                var size = diagnosis.Assignment!.Meter.Size;
                rate = book.TryResolve(new RatingKey(c.Id, c.ClassificationId, c.RouteId, c.ZoneId, c.BarangayId, size));
                if (rate is null) problem = new Problem(BillExceptionKind.NoRate, book.WhyNone(new RatingKey(c.Id, c.ClassificationId, c.RouteId, c.ZoneId, c.BarangayId, size), date, c.Classification.Name));
            }

            var plan = problem is null ? catchUp.For(diagnosis.Reading!, diagnosis.Assignment!) : null;
            if (plan is { Usage: < 0 })
                problem = new Problem(BillExceptionKind.ReadingRejected, $"The reading is below the last one billed, {plan.PreviousReading:0.###}. Reject it and read the meter again.");

            if (problem is not null)
            {
                if (bill is not null) RemoveDraft(bill);
                db.BillExceptions.Add(new BillException
                {
                    BillRunId = run.Id, ConsumerId = c.Id, AccountNo = c.AccountNo, ConsumerName = c.Name, RouteName = c.Route.Name,
                    Kind = problem.Kind, Message = problem.Message,
                });
                continue;
            }

            var reading = diagnosis.Reading!;
            var previousBalance = balances.GetValueOrDefault(c.Id);
            var computation = BillCalculator.Compute(new BillInput(plan?.Usage ?? reading.Consumption!.Value, rate!.Method, rate.Tiers, previousBalance, discounts.For(c.Id, diagnosis.Schedule!.BillDate),
                c.PenaltyExempt ? null : penalties.For(c.Id, diagnosis.Schedule!.BillDate, c.ClassificationId), null, surcharges.For(c, diagnosis.Schedule!.BillDate), consumerCharges.For(c.Id, diagnosis.Schedule!.BillDate), early.For(c.Id, diagnosis.Schedule!.BillDate, c.ClassificationId), plan?.Parts));
            if (bill is null) { bill = new Bill { Id = Guid.CreateVersion7(), ConsumerId = c.Id, BillingPeriodId = period.Id }; db.Bills.Add(bill); }
            else ClearLines(bill);

            Fill(bill, run.Id, c, reading, plan, diagnosis.Schedule!, diagnosis.Assignment!, rate, computation, Warnings(reading, previousBalance, discounts.EndsSoon(c.Id, diagnosis.Schedule!.BillDate), computation.Lines.Any(l => l.Kind == BillLineKind.Penalty), plan));
            db.BillLines.AddRange(LinesOf(bill.Id, computation));
            db.BillCoveredMonths.AddRange(CoveredBy(bill, plan));
        }

        await uow.CommitChangesAsync("", token);
        return await GetRunAsync(run.Id, token);
    }

    internal sealed record Problem(BillExceptionKind Kind, string Message);
    internal sealed record Diagnosis(Problem? Problem, Reading? Reading, ReadingSchedule? Schedule, MeterAssignment? Assignment);

    /// <summary>Why a consumer can't be billed yet, or what the bill is made from.</summary>
    internal static Diagnosis Diagnose(Consumer c, Dictionary<Guid, Reading> readings, Dictionary<Guid, ReadingSchedule> schedules, Dictionary<Guid, MeterAssignment> assignments)
    {
        assignments.TryGetValue(c.Id, out var assignment);
        schedules.TryGetValue(c.ZoneId, out var schedule);
        readings.TryGetValue(c.Id, out var reading);

        static Diagnosis Fail(BillExceptionKind kind, string message) => new(new Problem(kind, message), null, null, null);

        if (assignment is null) return Fail(BillExceptionKind.NoMeter, "This consumer has no meter.");
        if (schedule is null) return Fail(BillExceptionKind.NoSchedule, $"Zone {c.Route.Zone.Name} has no schedule for this period.");
        if (reading is null) return Fail(BillExceptionKind.NoReading, "No reading was entered.");
        return reading.ReadingState switch
        {
            ReadingStatus.Approved when reading.Consumption is not null => new Diagnosis(null, reading, schedule, assignment),
            ReadingStatus.Entered => Fail(BillExceptionKind.ReadingNotApproved, "The reading is entered but not approved yet."),
            ReadingStatus.Unread => Fail(BillExceptionKind.NotRead, $"The meter was not read{(reading.UnreadReason is { } why ? $": {why}" : "")}."),
            ReadingStatus.Rejected => Fail(BillExceptionKind.ReadingRejected, $"The reading was rejected{(reading.RejectionReason is { } why ? $": {why}" : "")}."),
            _ => Fail(BillExceptionKind.NoReading, "The reading has no consumption."),
        };
    }

    private static string? Warnings(Reading? reading, decimal previousBalance, bool discountEndsSoon, bool hasPenalty, CatchUpPlan? plan)
    {
        var warnings = new List<string>();
        if (reading?.Flags.HasFlag(ReadingFlags.Zero) == true) warnings.Add("No use");
        if (reading?.Flags.HasFlag(ReadingFlags.HighConsumption) == true) warnings.Add("High use");
        if (plan?.Earlier.Any() == true) warnings.Add("Earlier months");
        if (previousBalance < 0) warnings.Add("Credit balance");
        if (discountEndsSoon) warnings.Add("Discount ends soon");
        if (hasPenalty) warnings.Add("Has penalty");
        return warnings.Count == 0 ? null : string.Join(",", warnings);
    }

    private static void Fill(Bill bill, Guid runId, Consumer c, Reading reading, CatchUpPlan? plan, ReadingSchedule schedule, MeterAssignment assignment, ResolvedRate rate, BillComputation computation, string? warnings)
    {
        bill.BillRunId = runId;
        bill.ReadingId = reading.Id;
        bill.BillState = BillStatus.Draft;
        bill.AccountNo = c.AccountNo; bill.ConsumerName = c.Name; bill.Address = c.Address; bill.Classification = c.Classification.Name;
        bill.RouteName = c.Route.Name; bill.ZoneName = c.Route.Zone.Name; bill.BarangayName = c.Route.Zone.Barangay.Name; bill.MeterNo = assignment.Meter.MeterNo;
        bill.PreviousReading = plan?.PreviousReading ?? reading.PreviousReading; bill.CurrentReading = reading.CurrentReading!.Value; bill.Consumption = plan?.Usage ?? reading.Consumption!.Value; bill.ReadOn = reading.ReadOn;
        bill.RateSetId = rate.RateSetId; bill.RateSetName = rate.RateSetName;
        bill.BillDate = schedule.BillDate; bill.DueDate = schedule.DueDate; bill.PenaltyDate = schedule.PenaltyDate; bill.DisconnectionDate = schedule.DisconnectionDate;
        bill.CurrentCharges = computation.CurrentCharges; bill.PreviousBalance = computation.PreviousBalance; bill.TotalDue = computation.TotalDue;
        bill.Warnings = warnings;
    }

    private static void FillFlat(Bill bill, Guid runId, Consumer c, ReadingSchedule schedule, BillComputation computation, string? warnings)
    {
        bill.BillRunId = runId;
        bill.ReadingId = null;
        bill.BillState = BillStatus.Draft;
        bill.AccountNo = c.AccountNo; bill.ConsumerName = c.Name; bill.Address = c.Address; bill.Classification = c.Classification.Name;
        bill.RouteName = c.Route.Name; bill.ZoneName = c.Route.Zone.Name; bill.BarangayName = c.Route.Zone.Barangay.Name; bill.MeterNo = null;
        bill.PreviousReading = 0; bill.CurrentReading = 0; bill.Consumption = 0; bill.ReadOn = null;
        bill.RateSetId = null; bill.RateSetName = "Flat rate";
        bill.BillDate = schedule.BillDate; bill.DueDate = schedule.DueDate; bill.PenaltyDate = schedule.PenaltyDate; bill.DisconnectionDate = schedule.DisconnectionDate;
        bill.CurrentCharges = computation.CurrentCharges; bill.PreviousBalance = computation.PreviousBalance; bill.TotalDue = computation.TotalDue;
        bill.Warnings = warnings;
    }

    // Lines are added on their own, never assigned through the bill: a line with an id already set would be taken for an existing one.
    private static List<BillLine> LinesOf(Guid billId, BillComputation computation) =>
        computation.Lines.Select((l, i) => new BillLine
        {
            Id = Guid.CreateVersion7(), BillId = billId, SortOrder = i, Kind = l.Kind, Description = l.Description, Quantity = l.Quantity, Rate = l.Rate, Amount = l.Amount,
            SourceLedgerEntryId = l.SourceLedgerEntryId,
            PenaltyRuleId = l.PenaltyRuleId,
            ConsumerChargeId = l.ConsumerChargeId,
        }).ToList();

    private static List<BillCoveredMonth> CoveredBy(Bill bill, CatchUpPlan? plan) =>
        plan?.Earlier.Select(m => new BillCoveredMonth
        {
            Id = Guid.CreateVersion7(), BillId = bill.Id, ConsumerId = bill.ConsumerId, BillingPeriodId = m.PeriodId, ReadingId = m.ReadingId, Usage = m.Usage,
        }).ToList() ?? [];

    private void ClearLines(Bill bill)
    {
        db.BillLines.RemoveRange(bill.Lines);
        db.BillCoveredMonths.RemoveRange(bill.CoveredMonths);
    }

    private void RemoveDraft(Bill bill)
    {
        ClearLines(bill);
        db.Bills.Remove(bill);
    }

    // ── Post and release ───────────────────────────────────────────────────────────────────────────

    public async Task<PostResult> PostAsync(Guid runId, CancellationToken token)
    {
        var run = await db.BillRuns.Include(r => r.BillingPeriod).FirstOrDefaultAsync(r => r.Id == runId, token) ?? throw new NotFoundException("The bill run");
        if (run.BillingPeriod.IsLocked) throw new RuleException($"{run.BillingPeriod.Name} is locked. Reopen the month (with a reason) before posting more bills.");
        var drafts = await db.Bills.Include(b => b.Lines).Include(b => b.CoveredMonths).Include(b => b.Consumer)
            .Where(b => b.BillRunId == runId && b.BillState == BillStatus.Draft)
            .OrderBy(b => b.BarangayName).ThenBy(b => b.Consumer.Route.Zone.SortOrder).ThenBy(b => b.ZoneName).ThenBy(b => b.Consumer.Route.SortOrder).ThenBy(b => b.RouteName).ThenBy(b => b.Consumer.Sequence).ThenBy(b => b.AccountNo)
            .ToListAsync(token);
        if (drafts.Count == 0) throw new RuleException("There are no draft bills to post. Generate the bills first.");

        await EnsureNotStaleAsync(run.BillingPeriod, drafts, token);

        // What each consumer owes is what the ledger says now, not what it said when the proof list was made.
        var balances = await BalancesAsync(drafts.Select(b => b.ConsumerId).ToList(), token);
        var now = Now;
        foreach (var bill in drafts)
        {
            db.BillLines.RemoveRange(bill.Lines.Where(l => l.Kind == BillLineKind.PreviousBalance));
            var previous = balances.GetValueOrDefault(bill.ConsumerId);
            if (previous != 0)
                db.BillLines.Add(new BillLine
                {
                    Id = Guid.CreateVersion7(), BillId = bill.Id, SortOrder = bill.Lines.Count, Kind = BillLineKind.PreviousBalance,
                    Description = PreviousBalanceStep.Label(previous), Quantity = 1, Rate = previous, Amount = previous,
                });
            bill.PreviousBalance = previous;
            bill.TotalDue = bill.CurrentCharges + previous;

            bill.BillNumber = await numbers.NextAsync(NumberSeriesCodes.Bill, token);
            bill.BillState = BillStatus.Posted;
            bill.PostedAt = now;
            bill.PostedBy = user.UserId;

            // The water charge and the penalties are separate entries, so what is unpaid shows which is which.
            var penalty = bill.Lines.Where(l => l.Kind == BillLineKind.Penalty).Sum(l => l.Amount);
            if (bill.CurrentCharges - penalty != 0)
                db.LedgerEntries.Add(new LedgerEntry
                {
                    ConsumerId = bill.ConsumerId, EntryDate = bill.BillDate, Kind = LedgerEntryKind.Bill,
                    Description = $"Water bill {run.BillingPeriod.Name}", Reference = bill.BillNumber, Debit = bill.CurrentCharges - penalty,
                });
            if (penalty != 0)
                db.LedgerEntries.Add(new LedgerEntry
                {
                    ConsumerId = bill.ConsumerId, EntryDate = bill.BillDate, Kind = LedgerEntryKind.Penalty,
                    Description = $"Penalties on bill {bill.BillNumber}", Reference = bill.BillNumber, Debit = penalty,
                });
        }

        // From now on the rates these bills used can't be edited: the bills have to stay explainable.
        var rateSetIds = drafts.Where(b => b.RateSetId != null).Select(b => b.RateSetId!.Value).Distinct().ToList();
        foreach (var set in await db.RateSets.Where(r => rateSetIds.Contains(r.Id) && r.LockedAt == null).ToListAsync(token)) set.LockedAt = now;

        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        return new PostResult(drafts.Count, drafts.Sum(b => b.CurrentCharges), drafts.Sum(b => BillTotal.ToPay(b.TotalDue)));
    }

    /// <summary>What the bill charges by itself, before the penalties and incentives that earlier bills bring to it.</summary>
    private static decimal OwnCharges(Bill bill) =>
        bill.CurrentCharges - bill.Lines.Where(l => l.Kind is BillLineKind.Penalty or BillLineKind.EarlyPayment).Sum(l => l.Amount);

    /// <summary>
    /// A draft was made from readings and rates as they were. If either changed since (a reading rejected or
    /// corrected, a rate edited), posting it would make a bill nobody reviewed: ask for the bills to be made again.
    /// </summary>
    private async Task EnsureNotStaleAsync(BillingPeriod period, List<Bill> drafts, CancellationToken token)
    {
        var readingIds = drafts.Where(b => b.ReadingId != null).Select(b => b.ReadingId!.Value).ToList();
        var consumerIds = drafts.Select(b => b.ConsumerId).ToList();
        var readings = await db.Readings.AsNoTracking().Where(r => readingIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, token);
        var assignments = (await db.MeterAssignments.AsNoTracking().Include(a => a.Meter).Where(a => consumerIds.Contains(a.ConsumerId) && a.ToDate == null).ToListAsync(token))
            .GroupBy(a => a.ConsumerId).ToDictionary(g => g.Key, g => g.First());
        var catchUp = await CatchUpBook.LoadAsync(db, period, consumerIds, assignments.Values.Select(a => a.Id).ToList(), token);
        static bool SameMonths(Bill bill, CatchUpPlan? plan) =>
            bill.CoveredMonths.Select(m => (m.BillingPeriodId, m.ReadingId, m.Usage)).ToHashSet().SetEquals(plan?.Earlier.Select(m => (m.PeriodId, m.ReadingId, m.Usage)) ?? []);

        var discounts = await DiscountBook.LoadAsync(db, consumerIds, token);
        var books = new Dictionary<DateOnly, RateBook>();
        var stale = 0;
        var surchargeBook = await Surcharges.SurchargeBook.LoadAsync(db, token);
        var chargeBook = await ConsumerCharges.ConsumerChargeBook.LoadAsync(db, consumerIds, token);
        var early = await EarlyPaymentBook.LoadAsync(db, consumerIds, token);
        foreach (var bill in drafts)
        {
            // The month went on a later bill, or an earlier month was billed, corrected or locked meanwhile.
            if (catchUp.IsOnLaterBill(bill.ConsumerId)) { stale++; continue; }

            // A payment reversed (or received) since the draft changes what was earned.
            var charges = OwnCharges(bill);
            var earned = EarlyPaymentStep.Fit(early.For(bill.ConsumerId, bill.BillDate, bill.Consumer.ClassificationId), charges).Select(i => (i.SourceLedgerEntryId, i.Amount)).ToHashSet();
            if (!earned.SetEquals(bill.Lines.Where(l => l.Kind == BillLineKind.EarlyPayment).Select(l => (l.SourceLedgerEntryId ?? Guid.Empty, -l.Amount)))) { stale++; continue; }

            if (bill.ReadingId is null)
            {
                var flatPlan = catchUp.ForFlat(bill.ConsumerId);
                if (!SameMonths(bill, flatPlan)) { stale++; continue; }
                var flatNow = bill.Consumer.FlatRateAmount;
                var expected = flatNow is > 0
                    ? BillCalculator.Compute(new BillInput(0, RateMethod.WholeUsageBracket, [], 0, discounts.For(bill.ConsumerId, bill.BillDate), null, flatNow, surchargeBook.For(bill.Consumer, bill.BillDate), chargeBook.For(bill.ConsumerId, bill.BillDate), Parts: flatPlan?.Parts)).CurrentCharges
                    : -1m;
                if (expected != charges) stale++;
                continue;
            }
            if (!readings.TryGetValue(bill.ReadingId.Value, out var r) || r.ReadingState != ReadingStatus.Approved
                || r.CurrentReading != bill.CurrentReading || !assignments.TryGetValue(bill.ConsumerId, out var assignment)) { stale++; continue; }
            var plan = catchUp.For(r, assignment);
            if ((plan?.PreviousReading ?? r.PreviousReading) != bill.PreviousReading || !SameMonths(bill, plan)) { stale++; continue; }

            if (!books.TryGetValue(bill.BillDate, out var book)) books[bill.BillDate] = book = await RateBook.LoadAsync(db, bill.BillDate, token);
            var c = bill.Consumer;
            var rate = book.TryResolve(new RatingKey(c.Id, c.ClassificationId, c.RouteId, c.ZoneId, c.BarangayId, assignment.Meter.Size));
            if (rate is null || rate.RateSetId != bill.RateSetId
                || BillCalculator.Compute(new BillInput(bill.Consumption, rate.Method, rate.Tiers, 0, discounts.For(c.Id, bill.BillDate), null, null, surchargeBook.For(c, bill.BillDate), chargeBook.For(c.Id, bill.BillDate), Parts: plan?.Parts)).CurrentCharges != charges) stale++;
        }
        if (stale > 0)
            throw new RuleException($"{stale} bill{(stale == 1 ? " is" : "s are")} out of date: a reading, a rate, a payment or an earlier month's bill changed after the proof list was made. Generate the bills again, check them, then post.");
    }

    public async Task<ReleaseResult> ReleaseAsync(Guid runId, CancellationToken token)
    {
        if (!await db.BillRuns.AnyAsync(r => r.Id == runId, token)) throw new NotFoundException("The bill run");
        var posted = await db.Bills.Where(b => b.BillRunId == runId && b.BillState == BillStatus.Posted).ToListAsync(token);
        if (posted.Count == 0) throw new RuleException("There are no posted bills to release. Post the bills first.");

        var now = Now;
        foreach (var bill in posted) { bill.BillState = BillStatus.Released; bill.ReleasedAt = now; }
        await uow.CommitChangesAsync("", token);
        return new ReleaseResult(posted.Count);
    }

    // ── Remove ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<RemoveRunResult> RemoveAsync(Guid runId, RemoveRunRequest request, CancellationToken token)
    {
        var run = await db.BillRuns.Include(r => r.BillingPeriod).FirstOrDefaultAsync(r => r.Id == runId, token) ?? throw new NotFoundException("The bill run");
        EnsureCanRemoveFrom(run.BillingPeriod);
        var bills = await db.Bills.Include(b => b.Lines).Include(b => b.Consumer).Where(b => b.BillRunId == runId).OrderBy(b => b.AccountNo).ToListAsync(token);

        var (removed, kept) = await TakeBackAsync(bills, request.Reason, token);
        if (removed.Count == 0 && kept.Count > 0)
            throw new RuleException($"No bill of this run can be removed. {kept[0].ConsumerName} ({kept[0].BillNumber}): {kept[0].Reason}");

        if (kept.Count == 0)
        {
            db.BillExceptions.RemoveRange(await db.BillExceptions.Where(e => e.BillRunId == runId).ToListAsync(token));
            db.BillRuns.Remove(run);
        }
        await SaveRemovalAsync(token);
        return new RemoveRunResult(removed.Count, kept.Count == 0, kept);
    }

    public async Task<RunSummary> RemoveBillAsync(Guid billId, RemoveRunRequest request, CancellationToken token)
    {
        var bill = await db.Bills.Include(b => b.Lines).Include(b => b.Consumer).Include(b => b.BillingPeriod).FirstOrDefaultAsync(b => b.Id == billId, token) ?? throw new NotFoundException("The bill");
        EnsureCanRemoveFrom(bill.BillingPeriod);
        var runId = bill.BillRunId;

        var (_, kept) = await TakeBackAsync([bill], request.Reason, token);
        if (kept.Count > 0) throw new RuleException($"Bill {kept[0].BillNumber} can't be removed: {kept[0].Reason}");
        await SaveRemovalAsync(token);
        return await GetRunAsync(runId, token);
    }

    private static void EnsureCanRemoveFrom(BillingPeriod period)
    {
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked. Reopen the month (with a reason) before removing its bills.");
    }

    /// <summary>One save. Someone removing the same bills at the same moment finds them gone, and nothing is cancelled twice.</summary>
    private async Task SaveRemovalAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("These bills were just changed by someone else. Open the bill run again."); }
    }

    /// <summary>
    /// Marks the bills that may go as removed, cancels the posted ones in the ledger and frees the rates nothing uses
    /// any more. Saves nothing: the caller does, with its own changes.
    /// </summary>
    private async Task<(List<Bill> Removed, List<KeptBill> Kept)> TakeBackAsync(List<Bill> bills, string? why, CancellationToken token)
    {
        var final = bills.Where(b => b.BillState != BillStatus.Draft).ToList();
        var reason = final.Count > 0 ? Text.Required(why, "The reason", 150) : null;
        var ids = final.Select(b => b.ConsumerId).ToList();
        var ledger = (await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId)).ToListAsync(token)).ToLookup(l => l.ConsumerId);
        var kept = await KeptAsync(final, ledger, token);

        var removed = bills.Where(b => !kept.ContainsKey(b.Id)).ToList();
        foreach (var bill in removed)
        {
            if (bill.BillState != BillStatus.Draft)
                foreach (var entry in EntriesOf(bill, ledger[bill.ConsumerId]))
                    db.LedgerEntries.Add(new LedgerEntry
                    {
                        ConsumerId = bill.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Reversal, Credit = entry.Debit, Debit = entry.Credit,
                        Description = $"{(entry.Kind == LedgerEntryKind.Penalty ? "Penalties on bill" : "Bill")} {bill.BillNumber} removed: {reason}",
                        Reference = bill.BillNumber, ReversesEntryId = entry.Id,
                    });
            RemoveDraft(bill);
        }

        // Rates no remaining bill uses can be corrected again.
        var removedIds = removed.Select(b => b.Id).ToList();
        var rateSetIds = removed.Where(b => b.BillState != BillStatus.Draft && b.RateSetId != null).Select(b => b.RateSetId!.Value).Distinct().ToList();
        var stillUsed = await db.Bills.AsNoTracking().Where(b => b.RateSetId != null && rateSetIds.Contains(b.RateSetId.Value) && b.BillState != BillStatus.Draft && !removedIds.Contains(b.Id))
            .Select(b => b.RateSetId!.Value).Distinct().ToListAsync(token);
        foreach (var set in await db.RateSets.Where(r => rateSetIds.Contains(r.Id) && !stillUsed.Contains(r.Id)).ToListAsync(token)) set.LockedAt = null;

        return (removed, final.Where(b => kept.ContainsKey(b.Id)).Select(b => new KeptBill(b.AccountNo, b.ConsumerName, b.BillNumber!, kept[b.Id])).ToList());
    }

    /// <summary>The bill's own ledger lines: its charges and its penalties.</summary>
    private static List<LedgerEntry> EntriesOf(Bill bill, IEnumerable<LedgerEntry> ledger) =>
        ledger.Where(l => l.Reference == bill.BillNumber && l.Kind is (LedgerEntryKind.Bill or LedgerEntryKind.Penalty)).ToList();

    /// <summary>The posted bills that can't be taken back, each with the reason and what to do about it.</summary>
    private async Task<Dictionary<Guid, string>> KeptAsync(List<Bill> final, ILookup<Guid, LedgerEntry> ledger, CancellationToken token)
    {
        if (final.Count == 0) return [];
        var billIds = final.Select(b => b.Id).ToList();
        var consumerIds = final.Select(b => b.ConsumerId).ToList();
        var from = final.Min(b => b.BillDate);
        var disputed = (await db.BillDisputes.AsNoTracking().Where(d => billIds.Contains(d.BillId)).Select(d => d.BillId).ToListAsync(token)).ToHashSet();
        var adjusted = (await db.Adjustments.AsNoTracking().Where(a => a.BillId != null && billIds.Contains(a.BillId.Value)).Select(a => a.BillId!.Value).ToListAsync(token)).ToHashSet();
        var others = (await db.Bills.AsNoTracking().Where(b => consumerIds.Contains(b.ConsumerId) && b.BillDate >= from).Select(b => new { b.Id, b.ConsumerId, b.BillDate }).ToListAsync(token)).ToLookup(b => b.ConsumerId);
        var orders = (await db.DisconnectionOrders.AsNoTracking().Where(o => consumerIds.Contains(o.ConsumerId)
                && o.OrderState != DisconnectionStatus.Reconnected && o.OrderState != DisconnectionStatus.Rejected && o.OrderState != DisconnectionStatus.Cancelled)
            .Select(o => o.ConsumerId).ToListAsync(token)).ToHashSet();
        // A move that settled the old place's usage counted on from this bill's reading.
        var moves = (await db.ConnectionTransfers.AsNoTracking().Where(t => consumerIds.Contains(t.ConsumerId) && t.TransferState == TransferStatus.Completed && t.LastUsage != null)
            .Select(t => new { t.ConsumerId, t.MovedOn }).ToListAsync(token)).ToLookup(t => t.ConsumerId, t => t.MovedOn);
        // So did taking the meter off: its last usage was charged from this bill's reading.
        var readingIds = final.Where(b => b.ReadingId != null).Select(b => b.ReadingId!.Value).ToList();
        var settled = (await db.Readings.AsNoTracking().Where(r => readingIds.Contains(r.Id) && r.MeterAssignment != null && r.MeterAssignment.LastUsage != null).Select(r => r.Id).ToListAsync(token)).ToHashSet();

        string? Why(Bill bill)
        {
            var lines = ledger[bill.ConsumerId].ToList();
            var own = EntriesOf(bill, lines);
            var postedAt = own.Count > 0 ? own.Min(l => l.CreatedAt) : bill.PostedAt ?? DateTime.MaxValue;
            var undone = LedgerReversals.Undone(lines);
            bool Since(LedgerEntryKind kind) => lines.Any(l => l.Kind == kind && l.CreatedAt > postedAt && !undone.Contains(l.Id));

            if (others[bill.ConsumerId].Any(b => b.Id != bill.Id && b.BillDate > bill.BillDate)) return "a later bill was made. Remove the later bill first.";
            if (Since(LedgerEntryKind.Payment)) return "a payment was received after it. Reverse the payment first.";
            if (adjusted.Contains(bill.Id) || Since(LedgerEntryKind.Adjustment)) return "it has a credit or debit memo. Correct it with another memo.";
            if (disputed.Contains(bill.Id)) return "it was disputed. Correct it with a credit or debit memo.";
            if (orders.Contains(bill.ConsumerId)) return "the consumer is on the disconnection list.";
            if (moves[bill.ConsumerId].Any(day => day >= bill.BillDate)) return "the connection was transferred after it. Correct it with a credit or debit memo.";
            if (bill.ReadingId is { } read && settled.Contains(read)) return "its meter was taken off after it. Correct it with a credit or debit memo.";
            if (bill.Consumer.ConsumerState != ConsumerStatus.Active) return "the account is no longer active, so it would not be billed again.";
            return null;
        }
        return final.Select(b => (b.Id, Reason: Why(b))).Where(x => x.Reason is not null).ToDictionary(x => x.Id, x => x.Reason!);
    }

    // ── Reading back ───────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<RunSummary>> ListRunsAsync(Guid? periodId, CancellationToken token)
    {
        var q = db.BillRuns.AsNoTracking().AsQueryable();
        if (periodId is { } p) q = q.Where(r => r.BillingPeriodId == p);
        var runs = await q.Include(r => r.BillingPeriod).OrderByDescending(r => r.GeneratedAt).ToListAsync(token);
        return await SummariesAsync(runs, token);
    }

    public async Task<RunSummary> GetRunAsync(Guid runId, CancellationToken token)
    {
        var run = await db.BillRuns.AsNoTracking().Include(r => r.BillingPeriod).FirstOrDefaultAsync(r => r.Id == runId, token) ?? throw new NotFoundException("The bill run");
        return (await SummariesAsync([run], token)).Single();
    }

    private async Task<IReadOnlyList<RunSummary>> SummariesAsync(List<BillRun> runs, CancellationToken token)
    {
        var ids = runs.Select(r => r.Id).ToList();
        var bills = await db.Bills.AsNoTracking().Where(b => ids.Contains(b.BillRunId))
            .GroupBy(b => new { b.BillRunId, b.BillState })
            .Select(g => new { g.Key.BillRunId, g.Key.BillState, N = g.Count(), Charges = g.Sum(b => b.CurrentCharges), Due = g.Sum(b => b.TotalDue > 0 ? b.TotalDue : 0m), Advance = g.Sum(b => b.TotalDue < 0 ? -b.TotalDue : 0m) }).ToListAsync(token);
        var exceptions = await db.BillExceptions.AsNoTracking().Where(e => ids.Contains(e.BillRunId)).GroupBy(e => e.BillRunId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, token);
        var names = await ScopeNamesAsync(runs, token);

        return runs.Select(r =>
        {
            var mine = bills.Where(b => b.BillRunId == r.Id).ToList();
            int Count(BillStatus s) => mine.Where(b => b.BillState == s).Sum(b => b.N);
            var (drafts, posted, released) = (Count(BillStatus.Draft), Count(BillStatus.Posted), Count(BillStatus.Released));
            var status = drafts > 0 ? "Draft" : posted > 0 ? "Posted" : released > 0 ? "Released" : "No bills";
            return new RunSummary(r.Id, r.BillingPeriodId, r.BillingPeriod.Name, r.Scope, r.ScopeId, names.GetValueOrDefault(r.Id, "Whole location"),
                r.GeneratedAt, status, drafts, posted, released, exceptions.GetValueOrDefault(r.Id), mine.Sum(b => b.Charges), mine.Sum(b => b.Due), mine.Sum(b => b.Advance));
        }).ToList();
    }

    public async Task<PagedResult<BillListItem>> GetBillsAsync(Guid runId, BillQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var q = db.Bills.AsNoTracking().Where(b => b.BillRunId == runId);
        if (Text.Clean(query.Search) is { } search)
            q = q.Where(b => b.ConsumerName.Contains(search) || b.AccountNo.Contains(search) || (b.BillNumber != null && b.BillNumber.Contains(search)));
        if (query.WarningsOnly) q = q.Where(b => b.Warnings != null);
        if (query.State is { } state) q = q.Where(b => b.BillState == state);

        var total = await q.CountAsync(token);
        var rows = await q.OrderBy(b => b.BarangayName).ThenBy(b => b.Consumer.Route.Zone.SortOrder).ThenBy(b => b.ZoneName).ThenBy(b => b.Consumer.Route.SortOrder).ThenBy(b => b.RouteName).ThenBy(b => b.Consumer.Sequence).ThenBy(b => b.AccountNo)
            .Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<BillListItem>(rows.Select(ToListItem).ToList(), total, page, size);
    }

    public async Task<IReadOnlyList<ExceptionDto>> GetExceptionsAsync(Guid runId, CancellationToken token) =>
        (await db.BillExceptions.AsNoTracking().Where(e => e.BillRunId == runId)
            .OrderBy(e => db.Consumers.Where(c => c.Id == e.ConsumerId).Select(c => c.Route.Zone.SortOrder).FirstOrDefault())
            .ThenBy(e => db.Consumers.Where(c => c.Id == e.ConsumerId).Select(c => c.Route.SortOrder).FirstOrDefault())
            .ThenBy(e => e.RouteName).ThenBy(e => e.AccountNo)
            .Select(e => new
            {
                Row = e,
                Later = db.BillCoveredMonths.Where(m => m.ConsumerId == e.ConsumerId && m.BillingPeriodId == e.BillRun.BillingPeriodId && m.Bill.BillState != BillStatus.Draft)
                    .Select(m => new { m.Bill.BillingPeriod.Year, m.Bill.BillingPeriod.Month }).FirstOrDefault(),
            }).ToListAsync(token))
        .Select(x => new ExceptionDto(x.Row.ConsumerId, x.Row.AccountNo, x.Row.ConsumerName, x.Row.RouteName, x.Row.Kind.ToString(), x.Row.Message,
            x.Later is null ? null : new DateOnly(x.Later.Year, x.Later.Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture))).ToList();

    public async Task<BillDetail> GetBillAsync(Guid billId, CancellationToken token)
    {
        var bill = await db.Bills.AsNoTracking().Include(x => x.Lines).Include(x => x.CoveredMonths).ThenInclude(m => m.BillingPeriod).Include(x => x.BillingPeriod).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == billId, token) ?? throw new NotFoundException("The bill");
        return (await ToDetailsAsync([bill], token)).Single();
    }

    public async Task<IReadOnlyList<BillDetail>> GetRunBillDetailsAsync(Guid runId, CancellationToken token)
    {
        if (!await db.BillRuns.AnyAsync(r => r.Id == runId, token)) throw new NotFoundException("The bill run");
        var bills = await db.Bills.AsNoTracking().Include(x => x.Lines).Include(x => x.CoveredMonths).ThenInclude(m => m.BillingPeriod).Include(x => x.BillingPeriod).AsSplitQuery().Where(b => b.BillRunId == runId)
            .OrderBy(b => b.BarangayName).ThenBy(b => b.Consumer.Route.Zone.SortOrder).ThenBy(b => b.ZoneName).ThenBy(b => b.Consumer.Route.SortOrder).ThenBy(b => b.RouteName).ThenBy(b => b.Consumer.Sequence).ThenBy(b => b.AccountNo).ToListAsync(token);
        return await ToDetailsAsync(bills, token);
    }

    /// <summary>Makes the details of bills in the order given, finding every consumer's previous bill in one query.</summary>
    private async Task<IReadOnlyList<BillDetail>> ToDetailsAsync(IReadOnlyList<Bill> bills, CancellationToken token)
    {
        if (bills.Count == 0) return [];
        var consumerIds = bills.Select(b => b.ConsumerId).Distinct().ToList();
        var latest = bills.Max(b => b.BillDate);
        var earlier = await db.Bills.AsNoTracking().Where(x => consumerIds.Contains(x.ConsumerId) && x.BillState != BillStatus.Draft && x.BillDate < latest)
            .Select(x => new { x.ConsumerId, x.BillDate, x.DueDate, x.BillingPeriod.Year, x.BillingPeriod.Month, x.PreviousReading, x.CurrentReading, x.Consumption }).ToListAsync(token);
        var byConsumer = earlier.GroupBy(x => x.ConsumerId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.BillDate).ToList());

        PreviousBillInfo? PreviousOf(Bill b)
        {
            var p = byConsumer.GetValueOrDefault(b.ConsumerId)?.FirstOrDefault(x => x.BillDate < b.BillDate);
            if (p is null) return null;
            var from = new DateOnly(p.Year, p.Month, 1);
            return new PreviousBillInfo(p.BillDate, p.DueDate, from, from.AddMonths(1).AddDays(-1), p.PreviousReading, p.CurrentReading, p.Consumption);
        }
        var remarks = await BillRemarksBook.LoadAsync(db, consumerIds, token);
        // Who to hand the bill to now, so it is read from the consumer and not kept on the bill.
        var careOf = await db.Consumers.AsNoTracking().Where(c => consumerIds.Contains(c.Id) && c.CareOf != null).ToDictionaryAsync(c => c.Id, c => c.CareOf, token);
        return bills.Select(b => ToDetail(b, PreviousOf(b)) with { Remarks = remarks.For(b), CareOf = careOf.GetValueOrDefault(b.ConsumerId) }).ToList();
    }

    private static BillDetail ToDetail(Bill b, PreviousBillInfo? previous) =>
        new BillDetail(b.Id, b.BillNumber, b.BillState.ToString(), b.BillingPeriod.Name, b.ConsumerId, b.AccountNo, b.ConsumerName, b.Address, b.Classification,
            b.BarangayName, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.Consumption, b.ReadOn, b.RateSetName,
            b.BillDate, b.DueDate, b.PenaltyDate, b.DisconnectionDate, b.CurrentCharges, b.PreviousBalance, b.TotalDue, WarningList(b.Warnings),
            b.Lines.OrderBy(l => l.SortOrder).Select(l => new BillLineDto(l.Kind, l.Description, l.Quantity, l.Rate, l.Amount)).ToList(),
            b.CoveredMonths.Select(m => m.BillingPeriod).Append(b.BillingPeriod).Min(p => new DateOnly(p.Year, p.Month, 1)), new DateOnly(b.BillingPeriod.Year, b.BillingPeriod.Month, 1).AddMonths(1).AddDays(-1), previous,
            b.CoveredMonths.OrderBy(m => m.BillingPeriod.Year).ThenBy(m => m.BillingPeriod.Month).Select(m => new CoveredMonth(m.BillingPeriod.Name, m.Usage, m.ReadingId is not null)).ToList());

    private static BillListItem ToListItem(Bill b) => new(b.Id, b.BillNumber, b.ConsumerId, b.AccountNo, b.ConsumerName, b.ZoneName, b.RouteName,
        b.PreviousReading, b.CurrentReading, b.Consumption, b.CurrentCharges, b.PreviousBalance, BillTotal.ToPay(b.TotalDue), b.BillState.ToString(), WarningList(b.Warnings), BillTotal.AdvanceLeft(b.TotalDue));

    private static IReadOnlyList<string> WarningList(string? warnings) => warnings?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];

    // ── Board and usage ────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<BoardZoneRow>> GetBoardAsync(Guid periodId, CancellationToken token)
    {
        if (!await db.BillingPeriods.AnyAsync(p => p.Id == periodId, token)) throw new NotFoundException("The billing period");
        var zones = await db.Zones.AsNoTracking().Include(z => z.Barangay).Where(z => z.IsActive).OrderBy(z => z.Barangay.Name).ThenBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync(token);
        var schedules = await db.ReadingSchedules.AsNoTracking().Where(s => s.BillingPeriodId == periodId).ToDictionaryAsync(s => s.ZoneId, token);

        var consumers = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Active)
            .GroupBy(c => c.ZoneId).Select(g => new { Zone = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Zone, x => x.N, token);
        var withMeter = await db.MeterAssignments.AsNoTracking().Where(a => a.ToDate == null && a.Consumer.ConsumerState == ConsumerStatus.Active)
            .GroupBy(a => a.Consumer.ZoneId).Select(g => new { Zone = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Zone, x => x.N, token);
        var readings = await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == periodId)
            .Select(r => new { r.Consumer.ZoneId, r.ReadingState, Flagged = r.Flags != ReadingFlags.None }).ToListAsync(token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == periodId).Select(b => new { b.Consumer.ZoneId, b.BillState }).ToListAsync(token);
        var runIds = await db.BillRuns.AsNoTracking().Where(r => r.BillingPeriodId == periodId).Select(r => r.Id).ToListAsync(token);
        var exceptionConsumers = await db.BillExceptions.AsNoTracking().Where(e => runIds.Contains(e.BillRunId)).Select(e => e.ConsumerId).Distinct().ToListAsync(token);
        var exceptionZones = (await db.Consumers.AsNoTracking().Where(c => exceptionConsumers.Contains(c.Id)).Select(c => c.ZoneId).ToListAsync(token))
            .GroupBy(z => z).ToDictionary(g => g.Key, g => g.Count());

        return zones.Select(z =>
        {
            schedules.TryGetValue(z.Id, out var s);
            var rs = readings.Where(r => r.ZoneId == z.Id).ToList();
            var bs = bills.Where(b => b.ZoneId == z.Id).ToList();
            return new BoardZoneRow(
                z.Id, z.Name, z.Barangay.Name, s is not null, s?.ReadingFrom, s?.ReadingTo, s?.BillDate,
                consumers.GetValueOrDefault(z.Id), withMeter.GetValueOrDefault(z.Id),
                rs.Count(r => r.ReadingState is ReadingStatus.Entered or ReadingStatus.Approved), rs.Count(r => r.ReadingState == ReadingStatus.Approved),
                rs.Count(r => r.Flagged), rs.Count(r => r.ReadingState == ReadingStatus.Unread), rs.Count(r => r.ReadingState == ReadingStatus.Rejected),
                bs.Count(b => b.BillState == BillStatus.Draft), bs.Count(b => b.BillState == BillStatus.Posted), bs.Count(b => b.BillState == BillStatus.Released),
                exceptionZones.GetValueOrDefault(z.Id));
        }).ToList();
    }

    public async Task<IReadOnlyList<UsageRow>> GetUsageAsync(CancellationToken token)
    {
        var rows = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft)
            .GroupBy(b => new { b.BillingPeriod.Year, b.BillingPeriod.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, N = g.Count() }).ToListAsync(token);
        return rows.OrderByDescending(r => r.Year).ThenByDescending(r => r.Month)
            .Select(r => new UsageRow(r.Year, r.Month, new DateOnly(r.Year, r.Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), r.N)).ToList();
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    private static IQueryable<Consumer> InScope(IQueryable<Consumer> q, BillRunScope scope, Guid? id) => scope switch
    {
        BillRunScope.Barangay => q.Where(c => c.BarangayId == id),
        BillRunScope.Zone => q.Where(c => c.ZoneId == id),
        BillRunScope.Route => q.Where(c => c.RouteId == id),
        _ => q,
    };

    private async Task CheckScopeAsync(BillRunScope scope, Guid? scopeId, CancellationToken token)
    {
        if (scope == BillRunScope.Location)
        {
            if (scopeId is not null) throw new RuleException("A run for the whole location has no barangay, zone or route.");
            return;
        }
        if (scopeId is null) throw new RuleException($"Choose the {scope.ToString().ToLowerInvariant()} to bill.");
        var exists = scope switch
        {
            BillRunScope.Barangay => await db.Barangays.AnyAsync(x => x.Id == scopeId, token),
            BillRunScope.Zone => await db.Zones.AnyAsync(x => x.Id == scopeId, token),
            _ => await db.Routes.AnyAsync(x => x.Id == scopeId, token),
        };
        if (!exists) throw new RuleException($"That {scope.ToString().ToLowerInvariant()} was not found.");
    }

    private async Task<Dictionary<Guid, string>> ScopeNamesAsync(List<BillRun> runs, CancellationToken token)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var group in runs.Where(r => r.ScopeId is not null).GroupBy(r => r.Scope))
        {
            var ids = group.Select(r => r.ScopeId!.Value).Distinct().ToList();
            var found = group.Key switch
            {
                BillRunScope.Barangay => await db.Barangays.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
                BillRunScope.Zone => await db.Zones.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
                _ => await db.Routes.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
            };
            foreach (var run in group) names[run.Id] = found.FirstOrDefault(f => f.Id == run.ScopeId)?.Name ?? "—";
        }
        return names;
    }

    /// <summary>Balance = debits minus credits of each consumer's ledger.</summary>
    private async Task<Dictionary<Guid, decimal>> BalancesAsync(List<Guid> ids, CancellationToken token) =>
        await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId)).GroupBy(l => l.ConsumerId)
            .Select(g => new { Id = g.Key, Balance = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Id, x => x.Balance, token);
}
