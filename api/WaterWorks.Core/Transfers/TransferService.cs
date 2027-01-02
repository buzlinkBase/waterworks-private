using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Transfers;

public interface ITransferService
{
    Task<TransferRulesDto> GetRulesAsync(CancellationToken token);
    Task<TransferRulesDto> SaveRulesAsync(TransferRulesDto request, CancellationToken token);

    /// <summary>What the consumer owes under the location's rule, and what stops a transfer from being asked for.</summary>
    Task<TransferCheck> CheckAsync(Guid consumerId, CancellationToken token);

    Task<PagedResult<TransferDto>> SearchAsync(TransferQuery query, CancellationToken token);
    Task<TransferDto> GetAsync(Guid id, CancellationToken token);
    Task<TransferDto> RequestAsync(TransferRequest request, CancellationToken token);
    Task<TransferDto> SaveDocumentsAsync(Guid id, TransferDocumentsRequest request, CancellationToken token);
    Task<TransferDto> InspectAsync(Guid id, TransferInspectRequest request, CancellationToken token);
    Task<TransferDto> ApproveAsync(Guid id, CancellationToken token, string? note = null);
    Task<TransferDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token);

    /// <summary>Withdraws a transfer that was not carried out. Charges already made are taken back.</summary>
    Task<TransferDto> CancelAsync(Guid id, CancellationToken token);

    Task<MovePreview> PreviewMoveAsync(Guid id, DateOnly? on, decimal? reading, bool otherMeter, CancellationToken token);

    /// <summary>The crew moved it: the account now has the new address and route.</summary>
    Task<TransferDto> MoveAsync(Guid id, MoveRequest request, CancellationToken token);
}

/// <summary>
/// Moving a connection: asked for, inspected, approved, charged, paid, moved. The location's rules say which of these steps
/// it takes. The account is never replaced, so its number, bills, ledger and deposit go along. Nothing about the consumer
/// changes until the move is recorded.
/// </summary>
public sealed class TransferService(
    IUnitOfWorkService uow, INumberSeriesService numbers, IReceivablesService receivables, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals) : ITransferService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private const int MaxCharges = 20;
    private static readonly TransferStatus[] InProgress = [TransferStatus.ForInspection, TransferStatus.ForApproval, TransferStatus.Approved];

    private DateOnly Today => LocalClock.Today(clock);
    private string Me => user.Name ?? "Unknown";

    /// <summary>The number of the transfer a consumer has in progress, if any.</summary>
    internal static async Task<string?> OpenNumberAsync(WaterWorksContext db, Guid consumerId, CancellationToken token) =>
        await db.ConnectionTransfers.AsNoTracking().Where(t => t.ConsumerId == consumerId && InProgress.Contains(t.TransferState)).Select(t => t.TransferNumber).FirstOrDefaultAsync(token);

    // ── Rules ──────────────────────────────────────────────────────────────────────────────────────

    public Task<TransferRulesDto> GetRulesAsync(CancellationToken token) => TransferRules.ReadAsync(db, token);

    public async Task<TransferRulesDto> SaveRulesAsync(TransferRulesDto request, CancellationToken token)
    {
        await TransferRules.WriteAsync(db, request, token);
        await uow.CommitChangesAsync("", token);
        return await GetRulesAsync(token);
    }

    // ── Asking for it ──────────────────────────────────────────────────────────────────────────────

    public async Task<TransferCheck> CheckAsync(Guid consumerId, CancellationToken token)
    {
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var rules = await GetRulesAsync(token);
        var due = await receivables.GetDueAsync(consumerId, token);
        return new TransferCheck(await OwedAsync(consumerId, rules.Unpaid, due, [], token), due.Balance, await BlockerAsync(consumer, rules, token));
    }

    private async Task<string?> BlockerAsync(Consumer consumer, TransferRulesDto rules, CancellationToken token) =>
        StateBlocker(consumer.ConsumerState, rules)
        ?? (await OpenNumberAsync(db, consumer.Id, token) is { } number ? $"This consumer already has transfer {number} in progress." : null);

    private static string? StateBlocker(ConsumerStatus state, TransferRulesDto rules) => state switch
    {
        ConsumerStatus.Active => null,
        ConsumerStatus.Disconnected => rules.AllowDisconnected ? null : "The service is disconnected. Reconnect it first, or allow transfers of disconnected consumers in Settings.",
        ConsumerStatus.Applicant => "This connection is not active yet.",
        _ => "This account is closed.",
    };

    public async Task<TransferDto> RequestAsync(TransferRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to take a transfer request.");
        var consumer = await db.Consumers.Include(c => c.Route).FirstOrDefaultAsync(c => c.Id == request.ConsumerId, token) ?? throw new NotFoundException("The consumer");
        var rules = await GetRulesAsync(token);
        if (await BlockerAsync(consumer, rules, token) is { } blocker) throw new RuleException(blocker);
        if (!Enum.IsDefined(request.Kind)) throw new RuleException("Choose where the connection moves to.");
        if (request.WantedOn < Today) throw new RuleException("The day the consumer wants it moved can't be in the past.");
        CheckPlace(request.ToLatitude, request.ToLongitude);

        var newSite = request.Kind == TransferKind.NewSite;
        var route = newSite
            ? await db.Routes.FirstOrDefaultAsync(r => r.Id == request.ToRouteId, token) ?? throw new RuleException("Choose the route of the new address.")
            : consumer.Route;
        if (newSite && !route.IsActive) throw new RuleException("This route is inactive.");

        var owed = await OwedAsync(consumer.Id, rules.Unpaid, await receivables.GetDueAsync(consumer.Id, token), [], token);
        var exception = Text.Optional(request.UnpaidException, "The reason to move with a balance unpaid", 300);
        if (exception is not null && !rules.AllowException) throw new RuleException("This location does not move a connection with a balance unpaid.");
        if (owed <= 0) exception = null; // nothing to except

        var transfer = new ConnectionTransfer
        {
            Id = Guid.CreateVersion7(), TransferNumber = await numbers.NextAsync(NumberSeriesCodes.Transfer, token), Kind = request.Kind,
            ConsumerId = consumer.Id, Consumer = consumer,
            ToAddress = newSite ? Text.Required(request.ToAddress, "The new address", 300) : consumer.Address, ToRouteId = route.Id, ToRoute = route,
            ToLatitude = request.ToLatitude, ToLongitude = request.ToLongitude,
            Reason = Text.Required(request.Reason, "The reason", 300), AppliedBy = Text.Optional(request.AppliedBy, "Who applied", 200), WantedOn = request.WantedOn,
            Documents = Documents(request.Documents), OwedWhenRequested = owed, UnpaidException = exception,
            // An exception is only as good as the person who allowed it, so it is approved even where transfers are not.
            NeedsApproval = exception is not null || TransferRulesDto.Applies(rules.Approval, request.Kind),
            RequestedByUserId = userId, RequestedBy = Me, CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        RememberOldPlace(transfer, consumer);
        db.ConnectionTransfers.Add(transfer);
        if (rules.FeeOf(request.Kind) is > 0 and var fee)
            AddCharge(transfer, newSite ? "Transfer fee" : "Relocation fee", fee, isStandard: true);
        ReplaceAddedCharges(transfer, request.Charges ?? []);

        if (!TransferRulesDto.Applies(rules.Inspection, request.Kind)) await PassInspectionAsync(transfer, rules, token);
        await SaveAsync(token);
        return await GetAsync(transfer.Id, token);
    }

    private static void RememberOldPlace(ConnectionTransfer t, Consumer c)
    {
        t.FromAddress = c.Address; t.FromRouteName = c.Route.Name; t.FromLatitude = c.Latitude; t.FromLongitude = c.Longitude;
    }

    private static void CheckPlace(decimal? latitude, decimal? longitude)
    {
        if (latitude is < -90 or > 90) throw new RuleException("Latitude must be between -90 and 90.");
        if (longitude is < -180 or > 180) throw new RuleException("Longitude must be between -180 and 180.");
        if (latitude is null != longitude is null) throw new RuleException("Enter both the latitude and the longitude, or neither.");
    }

    private static string? Documents(IReadOnlyList<string>? list) => Text.Optional(string.Join('\n', TransferRules.Lines(string.Join('\n', list ?? []))), "The documents", 500);

    private void AddCharge(ConnectionTransfer t, string description, decimal amount, bool isStandard)
    {
        var line = new ConnectionTransferCharge { Id = Guid.CreateVersion7(), TransferId = t.Id, Description = description, Amount = amount, IsStandard = isStandard, SortOrder = t.Charges.Count + 1 };
        t.Charges.Add(line);
        db.ConnectionTransferCharges.Add(line);
    }

    private void ReplaceAddedCharges(ConnectionTransfer t, IReadOnlyList<TransferChargeRequest> lines)
    {
        if (lines.Count > MaxCharges) throw new RuleException($"A transfer can have at most {MaxCharges} added charges.");
        foreach (var old in t.Charges.Where(c => !c.IsStandard).ToList()) { t.Charges.Remove(old); db.ConnectionTransferCharges.Remove(old); }
        foreach (var line in lines)
        {
            var description = Text.Required(line.Description, "What the charge is for", 200);
            if (line.Amount <= 0 || decimal.Round(line.Amount, 2) != line.Amount) throw new RuleException($"{description}: the amount must be more than 0, with at most two decimals.");
            AddCharge(t, description, line.Amount, isStandard: false);
        }
    }

    public async Task<TransferDto> SaveDocumentsAsync(Guid id, TransferDocumentsRequest request, CancellationToken token)
    {
        var t = await LoadAsync(id, true, token);
        if (!InProgress.Contains(t.TransferState)) throw new RuleException("This transfer is finished, so its documents can't change.");
        t.Documents = Documents(request.Documents);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    // ── Deciding ───────────────────────────────────────────────────────────────────────────────────

    public async Task<TransferDto> InspectAsync(Guid id, TransferInspectRequest request, CancellationToken token)
    {
        var t = await LoadAsync(id, true, token);
        if (t.TransferState != TransferStatus.ForInspection) throw new RuleException("Only a transfer waiting for inspection can be inspected.");
        var on = request.InspectedOn ?? Today;
        if (on > Today) throw new RuleException("The inspection can't be dated in the future.");
        CheckPlace(request.Latitude, request.Longitude);

        t.InspectedOn = on; t.InspectedBy = Me; t.InspectionNotes = Text.Required(request.Notes, "The inspection note", 1000);
        if (request.Latitude is not null) { t.ToLatitude = request.Latitude; t.ToLongitude = request.Longitude; }
        if (request.Charges is { } lines) ReplaceAddedCharges(t, lines);
        if (request.Passed) await PassInspectionAsync(t, await GetRulesAsync(token), token);
        else Decide(t, TransferStatus.Rejected, "The inspection failed.");
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>On to approval, or straight to the crew where the location asks for none.</summary>
    private async Task PassInspectionAsync(ConnectionTransfer t, TransferRulesDto rules, CancellationToken token)
    {
        if (!t.NeedsApproval) { Clear(t, rules); return; }
        t.TransferState = TransferStatus.ForApproval;
        await approvals.StartAsync(ApprovalSubjects.From(t) with { RequestedAt = clock.GetUtcNow().UtcDateTime }, token);
    }

    public async Task<TransferDto> ApproveAsync(Guid id, CancellationToken token, string? note = null)
    {
        var t = await LoadAsync(id, true, token);
        if (t.TransferState != TransferStatus.ForApproval) throw new RuleException("Only a transfer waiting for approval can be approved.");
        var rules = await GetRulesAsync(token);
        EnsureDocuments(t, rules);
        if ((await approvals.ApproveAsync(ApprovalSubjects.From(t), note, token)).Final)
        {
            Clear(t, rules);
            t.DecidedBy = Me; t.DecidedAt = clock.GetUtcNow().UtcDateTime;
        }
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>The transfer may go ahead: its charges go on the account, to be paid at the cashier like any other.</summary>
    private void Clear(ConnectionTransfer t, TransferRulesDto rules)
    {
        EnsureDocuments(t, rules);
        foreach (var charge in t.Charges)
        {
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = t.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Fee,
                Description = charge.Description, Reference = t.TransferNumber, Debit = charge.Amount,
            };
            db.LedgerEntries.Add(entry);
            charge.LedgerEntryId = entry.Id;
        }
        t.TransferState = TransferStatus.Approved;
    }

    private static void EnsureDocuments(ConnectionTransfer t, TransferRulesDto rules)
    {
        if (rules.DocumentsRequired && Missing(t, rules) is { Count: > 0 } missing) throw new RuleException($"Not on file yet: {string.Join("; ", missing)}.");
    }

    private static List<string> Missing(ConnectionTransfer t, TransferRulesDto rules)
    {
        var have = TransferRules.Lines(t.Documents);
        return rules.Documents.Where(d => !have.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    public async Task<TransferDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var t = await LoadAsync(id, true, token);
        if (t.TransferState is not (TransferStatus.ForInspection or TransferStatus.ForApproval)) throw new RuleException("Only a transfer that is not cleared yet can be rejected.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        if (t.TransferState == TransferStatus.ForApproval) await approvals.DeclineAsync(ApprovalSubjects.From(t), reason, token);
        Decide(t, TransferStatus.Rejected, reason);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private void Decide(ConnectionTransfer t, TransferStatus state, string reason)
    {
        t.TransferState = state; t.DecidedBy = Me; t.DecidedAt = clock.GetUtcNow().UtcDateTime; t.DecisionReason = reason;
    }

    public async Task<TransferDto> CancelAsync(Guid id, CancellationToken token)
    {
        var t = await LoadAsync(id, true, token);
        if (!InProgress.Contains(t.TransferState)) throw new RuleException("This transfer is finished, so it can't be cancelled.");
        var charged = t.Charges.Where(c => c.LedgerEntryId is not null).ToList();
        var entries = charged.Select(c => c.LedgerEntryId!.Value).ToList();
        if (await db.PaymentAllocations.AnyAsync(a => entries.Contains(a.LedgerEntryId) && a.Payment.PaymentState == PaymentStatus.Posted, token))
            throw new RuleException("Some of its charges were already paid. Reverse that payment first, then cancel.");
        foreach (var charge in charged)
            db.LedgerEntries.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = t.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Reversal,
                Description = $"{charge.Description} cancelled: the transfer was cancelled", Reference = t.TransferNumber, Credit = charge.Amount, ReversesEntryId = charge.LedgerEntryId,
            });
        if (t.TransferState == TransferStatus.ForApproval) await approvals.CancelAsync(ApprovalType.Transfer, t.Id, token);
        t.TransferState = TransferStatus.Cancelled;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    // ── The move ───────────────────────────────────────────────────────────────────────────────────

    public async Task<MovePreview> PreviewMoveAsync(Guid id, DateOnly? on, decimal? reading, bool otherMeter, CancellationToken token)
    {
        var t = await LoadAsync(id, false, token);
        var rules = await GetRulesAsync(token);
        var state = await StateAsync(t, rules, token);
        var charge = await FinalCharge.WorkOutAsync(db, t.Consumer, on ?? Today, reading, token);
        var settles = charge.NeedsReading && (otherMeter || rules.ChargeUsageAtMove);
        return new MovePreview(state.Blockers, charge.Meter?.Meter.MeterNo, settles, charge.From, charge.LastReading, settles ? charge.Usage : 0m,
            settles ? charge.Computation?.Lines.Select(l => new FinalChargeLine(l.Description, l.Amount)).ToList() ?? [] : [], settles ? charge.Amount : 0m);
    }

    public async Task<TransferDto> MoveAsync(Guid id, MoveRequest request, CancellationToken token)
    {
        var t = await LoadAsync(id, true, token);
        if (t.TransferState != TransferStatus.Approved) throw new RuleException("Only a cleared transfer can be carried out.");
        var rules = await GetRulesAsync(token);
        if ((await StateAsync(t, rules, token)).Blockers is { Count: > 0 } blockers) throw new RuleException(string.Join(" ", blockers));
        var on = request.On ?? Today;
        if (on > Today) throw new RuleException("The move can't be dated in the future.");
        if (on < t.WantedOn) throw new RuleException($"The consumer asked for the move on {t.WantedOn:MMMM d, yyyy} or later.");
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == on.Year && p.Month == on.Month, token))
            throw new RuleException($"{on.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is locked, so the move can't be dated in it.");

        t.MoveNotes = Text.Optional(request.Notes, "The note", 500);
        await MoveMeterAsync(t, rules, on, request, token);

        var c = t.Consumer;
        RememberOldPlace(t, c);
        if (t.Kind == TransferKind.NewSite)
        {
            var route = await db.Routes.Include(r => r.Zone).FirstAsync(r => r.Id == t.ToRouteId, token);
            if (c.RouteId != route.Id)
            {
                c.Sequence = WalkingOrder.Next(await db.Consumers.Where(x => x.RouteId == route.Id).MaxAsync(x => (int?)x.Sequence, token) ?? 0);
                c.RouteId = route.Id; c.ZoneId = route.ZoneId; c.BarangayId = route.Zone.BarangayId;
            }
            c.Address = t.ToAddress;
            // The old pin would point at the wrong house.
            c.Latitude = t.ToLatitude; c.Longitude = t.ToLongitude;
        }
        else if (t.ToLatitude is not null) { c.Latitude = t.ToLatitude; c.Longitude = t.ToLongitude; }

        t.TransferState = TransferStatus.Completed;
        t.MovedOn = on; t.MovedBy = Me;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>
    /// The same meter normally moves as it is, and the next bill covers the whole month. When another one is fitted, or the
    /// location settles at the move, the old place's usage is charged now and counting starts again from there.
    /// </summary>
    private async Task MoveMeterAsync(ConnectionTransfer t, TransferRulesDto rules, DateOnly on, MoveRequest request, CancellationToken token)
    {
        var other = request.NewMeterId is { } wanted ? await FreeMeterAsync(wanted, request.NewMeterReading, token) : null;
        var before = await FinalCharge.WorkOutAsync(db, t.Consumer, on, null, token);
        var settles = before.Meter is not null && (other is not null || (rules.ChargeUsageAtMove && before.NeedsReading));
        if (before.Meter is { } worn && on < worn.FromDate) throw new RuleException("The move can't be before the meter was installed.");

        if (!settles)
        {
            if (before.NeedsReading && request.Reading is { } seen)
            {
                if (seen < before.LastReading) throw new RuleException($"The reading can't be below the last one, {before.LastReading:0.###}. If that one is wrong, reject it on the Readings page first.");
                if (decimal.Round(seen, 3) != seen) throw new RuleException("A reading can have at most three decimals.");
                t.MoveReading = seen;
            }
            if (other is not null) { Fit(t, other, on, request.NewMeterReading); t.NewMeterId = other.Id; } // had none until now
            return;
        }

        if (before.NeedsReading && request.Reading is null)
            t.UnreadableReason = Text.Optional(request.UnreadableReason, "The reason", 200) ?? throw new RuleException("Enter the meter reading, or say why the meter could not be read.");
        // A meter that can't be read is settled at the last reading known.
        var final = request.Reading ?? (before.NeedsReading ? before.LastReading : null);
        if (before.NeedsReading) await ChargeLastUsageAsync(t, on, final!.Value, token);
        t.MoveReading = request.Reading;

        var assignment = await db.MeterAssignments.Include(a => a.Meter).Include(a => a.Consumer).FirstAsync(a => a.Id == before.Meter!.Id, token);
        if (final < assignment.InitialReading) throw new RuleException("The reading can't be below the reading the meter was installed at.");
        assignment.ToDate = on; assignment.FinalReading = final;
        if (other is null) { Fit(t, assignment.Meter, on, final!.Value); return; }
        MeterService.TakeOff(db, user, clock, assignment, request.OldMeterDefective);
        Fit(t, other, on, request.NewMeterReading);
        t.NewMeterId = other.Id;
    }

    private async Task<Meter> FreeMeterAsync(Guid id, decimal reading, CancellationToken token)
    {
        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == id, token) ?? throw new RuleException("Choose the new meter from the list.");
        if (meter.MeterState == MeterStatus.Defective) throw new RuleException("This meter is marked defective.");
        if (await db.MeterAssignments.AnyAsync(a => a.MeterId == id && a.ToDate == null, token)) throw new RuleException($"Meter {meter.MeterNo} is already on a consumer.");
        if (reading < 0 || decimal.Round(reading, 3) != reading) throw new RuleException("The new meter's reading must be 0 or more, with at most three decimals.");
        return meter;
    }

    private void Fit(ConnectionTransfer t, Meter meter, DateOnly on, decimal reading)
    {
        db.MeterAssignments.Add(new MeterAssignment { Id = Guid.CreateVersion7(), ConsumerId = t.ConsumerId, MeterId = meter.Id, FromDate = on, InitialReading = reading });
        meter.MeterState = MeterStatus.Installed;
    }

    private async Task ChargeLastUsageAsync(ConnectionTransfer t, DateOnly on, decimal reading, CancellationToken token)
    {
        var charge = await FinalCharge.WorkOutAsync(db, t.Consumer, on, reading, token);
        t.LastUsage = charge.Usage; t.LastCharge = charge.Amount;
        t.LastChargeDetail = charge.Detail is { Length: > 2000 } d ? d[..2000] : charge.Detail;
        if (charge.Amount > 0)
        {
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = t.ConsumerId, EntryDate = on, Kind = LedgerEntryKind.Bill, Reference = t.TransferNumber, Debit = charge.Amount,
                Description = $"Last usage before transfer, {charge.From:0.###} to {reading:0.###} ({charge.Usage:0.###} m³)",
            };
            db.LedgerEntries.Add(entry);
            t.LastChargeEntryId = entry.Id;
        }
        await charge.TakeBackCoveredAsync(db, t.ConsumerId, $"Charged at transfer {t.TransferNumber}.", user.UserId, clock.GetUtcNow().UtcDateTime, token);
    }

    // ── What must be paid ──────────────────────────────────────────────────────────────────────────

    private sealed record State(decimal Owed, decimal ChargesOpen, HashSet<Guid> OpenIds, IReadOnlyList<string> Blockers);

    /// <summary>What still stands between a transfer and the move.</summary>
    private async Task<State> StateAsync(ConnectionTransfer t, TransferRulesDto rules, CancellationToken token)
    {
        if (!InProgress.Contains(t.TransferState)) return new State(0m, 0m, await OpenIdsAsync(t, token), []);
        var due = await receivables.GetDueAsync(t.ConsumerId, token);
        var own = t.Charges.Where(c => c.LedgerEntryId is not null).Select(c => c.LedgerEntryId!.Value).ToHashSet();
        var openIds = due.OpenItems.Select(i => i.LedgerEntryId).Where(own.Contains).ToHashSet();
        var chargesOpen = due.OpenItems.Where(i => own.Contains(i.LedgerEntryId)).Sum(i => i.Open);
        var owed = await OwedAsync(t.ConsumerId, rules.Unpaid, due, own, token);

        var blockers = new List<string>();
        if (StateBlocker(t.Consumer.ConsumerState, rules) is { } state) blockers.Add(state);
        if (owed > 0 && t.UnpaidException is null) blockers.Add($"{owed:N2} {(rules.Unpaid == UnpaidRule.OverdueOnly ? "is overdue" : "is still unpaid")} on the account.");
        if (rules.PayChargesFirst && chargesOpen > 0) blockers.Add($"The transfer's charges are not paid yet ({chargesOpen:N2}).");
        return new State(owed, chargesOpen, openIds, blockers);
    }

    private async Task<HashSet<Guid>> OpenIdsAsync(ConnectionTransfer t, CancellationToken token) =>
        t.Charges.All(c => c.LedgerEntryId is null) ? [] : (await receivables.GetDueAsync(t.ConsumerId, token)).OpenItems.Select(i => i.LedgerEntryId).ToHashSet();

    /// <summary>The unpaid charges the location's rule counts, leaving out the transfer's own.</summary>
    private async Task<decimal> OwedAsync(Guid consumerId, UnpaidRule rule, ConsumerDue due, HashSet<Guid> own, CancellationToken token)
    {
        if (rule == UnpaidRule.Nothing) return 0m;
        var open = due.OpenItems.Where(i => !own.Contains(i.LedgerEntryId)).ToList();
        if (rule == UnpaidRule.Everything || open.Count == 0) return open.Sum(i => i.Open);

        // Not overdue: a bill (with what was charged on it) whose due date has not passed. Everything else has no later date to wait for.
        var today = Today;
        var notYetDue = (await db.Bills.AsNoTracking().Where(b => b.ConsumerId == consumerId && b.BillState != BillStatus.Draft && b.BillNumber != null && b.DueDate >= today).Select(b => b.BillNumber!).ToListAsync(token)).ToHashSet();
        return open.Where(i => i.Reference is null || !notYetDue.Contains(i.Reference)).Sum(i => i.Open);
    }

    // ── Reading back ───────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<TransferDto>> SearchAsync(TransferQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = Query(false);
        if (Text.Clean(query.Search) is { } search)
            q = q.Where(t => t.TransferNumber.Contains(search) || t.Consumer.Name.Contains(search) || t.Consumer.AccountNo.Contains(search) || (t.ToAddress != null && t.ToAddress.Contains(search)));
        if (query.ConsumerId is { } only) q = q.Where(t => t.ConsumerId == only);
        if (query.Status == "Open") q = q.Where(t => InProgress.Contains(t.TransferState));
        else if (query.Status is { Length: > 0 } name)
        {
            if (!Enum.TryParse<TransferStatus>(name, out var state)) throw new RuleException("Unknown status.");
            q = q.Where(t => t.TransferState == state);
        }
        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(t => t.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<TransferDto>(await ToDtosAsync(rows, token), total, page, size);
    }

    public async Task<TransferDto> GetAsync(Guid id, CancellationToken token) => (await ToDtosAsync([await LoadAsync(id, false, token)], token)).Single();

    private IQueryable<ConnectionTransfer> Query(bool tracking)
    {
        var q = db.ConnectionTransfers.Include(t => t.Consumer).ThenInclude(c => c.Route).Include(t => t.ToRoute).Include(t => t.Charges).AsQueryable();
        return tracking ? q : q.AsNoTracking();
    }

    private async Task<ConnectionTransfer> LoadAsync(Guid id, bool tracking, CancellationToken token) =>
        await Query(tracking).FirstOrDefaultAsync(t => t.Id == id, token) ?? throw new NotFoundException("The transfer");

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this. Refresh and try again."); }
    }

    private async Task<List<TransferDto>> ToDtosAsync(List<ConnectionTransfer> rows, CancellationToken token)
    {
        var rules = await GetRulesAsync(token);
        var waiting = rows.Where(t => t.TransferState == TransferStatus.ForApproval).Select(ApprovalSubjects.From).ToList();
        var infos = waiting.Count > 0 ? await approvals.DescribeAsync(waiting, token) : null;
        var meterIds = rows.Where(t => t.NewMeterId is not null).Select(t => t.NewMeterId!.Value).ToList();
        var meters = meterIds.Count > 0 ? await db.Meters.AsNoTracking().Where(m => meterIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.MeterNo, token) : [];

        var result = new List<TransferDto>();
        foreach (var t in rows)
        {
            var state = await StateAsync(t, rules, token);
            result.Add(new TransferDto(
                t.Id, t.TransferNumber, t.TransferState.ToString(), t.Kind.ToString(), t.ConsumerId, t.Consumer.AccountNo, t.Consumer.Name, t.Consumer.ConsumerState.ToString(),
                t.FromAddress, t.FromRouteName, t.ToAddress, t.ToRouteId, t.ToRoute.Name, t.ToLatitude, t.ToLongitude,
                t.Reason, t.AppliedBy, t.WantedOn, TransferRules.Lines(t.Documents), InProgress.Contains(t.TransferState) ? Missing(t, rules) : [],
                t.OwedWhenRequested, t.UnpaidException, t.RequestedBy, t.CreatedAt, t.RequestedByUserId == user.UserId,
                t.InspectedOn, t.InspectedBy, t.InspectionNotes, t.DecidedBy, t.DecidedAt, t.DecisionReason,
                t.MovedOn, t.MovedBy, t.MoveNotes, t.MoveReading, t.UnreadableReason, t.NewMeterId is { } m ? meters.GetValueOrDefault(m) : null, t.LastUsage, t.LastCharge,
                t.Charges.OrderBy(c => c.SortOrder).Select(c => new TransferChargeDto(c.Id, c.Description, c.Amount, c.IsStandard,
                    c.LedgerEntryId is { } l && t.TransferState != TransferStatus.Cancelled && !state.OpenIds.Contains(l))).ToList(),
                t.Charges.Sum(c => c.Amount), state.ChargesOpen, state.Owed, state.Blockers, infos?.GetValueOrDefault(t.Id)));
        }
        return result;
    }
}
