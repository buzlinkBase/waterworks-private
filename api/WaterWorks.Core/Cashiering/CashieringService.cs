using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Cashiering;

public interface ICashieringService
{
    Task<IReadOnlyList<ChannelDto>> GetChannelsAsync(CancellationToken token);

    Task<SessionDto?> GetMySessionAsync(CancellationToken token);
    Task<SessionDto> OpenSessionAsync(OpenSessionRequest request, CancellationToken token);
    Task<SessionDto> CloseSessionAsync(CloseSessionRequest request, CancellationToken token);
    Task<IReadOnlyList<SessionDto>> ListSessionsAsync(bool allCashiers, DateOnly? from, DateOnly? to, CancellationToken token);

    Task<IReadOnlyList<ConsumerHit>> LookupAsync(string? search, CancellationToken token);

    /// <summary>Every consumer of the location by account number, a page at a time. <paramref name="search"/> narrows them.</summary>
    Task<PagedResult<ConsumerHit>> BrowseAsync(string? search, int page, CancellationToken token);
    Task<DueDto> GetDueAsync(Guid consumerId, CancellationToken token);

    /// <summary><paramref name="canBackdate"/>: the caller holds the permission to date a payment before today.</summary>
    Task<PaymentDto> ReceiveAsync(ReceivePaymentRequest request, CancellationToken token, bool canBackdate = true);
    Task<PaymentDto> ReverseAsync(Guid paymentId, ReversePaymentRequest request, CancellationToken token);

    /// <summary>Takes back a reversal made by mistake: the payment counts again, with its receipt number and its own date.</summary>
    Task<PaymentDto> UndoReversalAsync(Guid paymentId, UndoReversalRequest request, CancellationToken token);
    Task<PaymentDto> GetPaymentAsync(Guid paymentId, CancellationToken token);
    Task<PagedResult<PaymentDto>> SearchPaymentsAsync(PaymentQuery query, bool allCashiers, CancellationToken token);
    Task<CollectionReport> GetCollectionsAsync(DateOnly from, DateOnly to, CancellationToken token);
}

public sealed class CashieringService(
    IUnitOfWorkService uow, INumberSeriesService numbers, IReceivablesService receivables, ICurrentUser user, TimeProvider clock) : ICashieringService
{
    private readonly WaterWorksContext db = uow.Context;

    private const decimal MaxAmount = 100_000_000m;
    private const int HitsPerPage = 10;
    private DateOnly Today => LocalClock.Today(clock);

    public async Task<IReadOnlyList<ChannelDto>> GetChannelsAsync(CancellationToken token) =>
        await db.PaymentChannels.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new ChannelDto(c.Id, c.Code, c.Name, c.IsCash, c.IsBiller)).ToListAsync(token);

    // ── Sessions ───────────────────────────────────────────────────────────────────────────────────

    public async Task<SessionDto?> GetMySessionAsync(CancellationToken token)
    {
        var session = await OpenSessionOfCallerAsync(token);
        return session is null ? null : await ToDtoAsync(session, token);
    }

    public async Task<SessionDto> OpenSessionAsync(OpenSessionRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to open a cash session.");
        if (await OpenSessionOfCallerAsync(token) is not null) throw new RuleException("You already have an open session. Close it before opening another.");
        if (request.OpeningFloat < 0 || decimal.Round(request.OpeningFloat, 2) != request.OpeningFloat) throw new RuleException("The opening cash must be an amount of 0 or more, with at most two decimals.");

        var session = new CashSession
        {
            Id = Guid.CreateVersion7(), CashierUserId = userId, CashierName = user.Name ?? "Cashier", BusinessDate = Today,
            OpenedAt = clock.GetUtcNow().UtcDateTime, OpeningFloat = request.OpeningFloat,
        };
        db.CashSessions.Add(session);
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(session, token);
    }

    public async Task<SessionDto> CloseSessionAsync(CloseSessionRequest request, CancellationToken token)
    {
        var session = await OpenSessionOfCallerAsync(token) ?? throw new RuleException("You have no open session to close.");
        if (request.CountedCash < 0 || decimal.Round(request.CountedCash, 2) != request.CountedCash) throw new RuleException("The counted cash must be an amount of 0 or more, with at most two decimals.");

        var totals = await ToDtoAsync(session, token);
        var variance = request.CountedCash - totals.ExpectedCash;
        var notes = Text.Optional(request.Notes, "The note", 500);
        if (variance != 0 && notes is null) throw new RuleException($"The count differs from what is expected by {Math.Abs(variance):N2}. Write what happened in the note.");

        session.SessionState = CashSessionStatus.Closed;
        session.ClosedAt = clock.GetUtcNow().UtcDateTime;
        session.ExpectedCash = totals.ExpectedCash;
        session.CountedCash = request.CountedCash;
        session.Variance = variance;
        session.Notes = notes;
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(session, token);
    }

    public async Task<IReadOnlyList<SessionDto>> ListSessionsAsync(bool allCashiers, DateOnly? from, DateOnly? to, CancellationToken token)
    {
        var q = db.CashSessions.AsNoTracking().AsQueryable();
        if (!allCashiers) q = q.Where(s => s.CashierUserId == user.UserId);
        if (from is { } f) q = q.Where(s => s.BusinessDate >= f);
        if (to is { } t) q = q.Where(s => s.BusinessDate <= t);
        var sessions = await q.OrderByDescending(s => s.OpenedAt).Take(200).ToListAsync(token);
        var result = new List<SessionDto>();
        foreach (var session in sessions) result.Add(await ToDtoAsync(session, token));
        return result;
    }

    private async Task<CashSession?> OpenSessionOfCallerAsync(CancellationToken token)
    {
        var userId = user.UserId;
        return userId is null ? null : await db.CashSessions.FirstOrDefaultAsync(s => s.CashierUserId == userId && s.SessionState == CashSessionStatus.Open, token);
    }

    private async Task<SessionDto> ToDtoAsync(CashSession s, CancellationToken token)
    {
        var received = await db.Payments.AsNoTracking().Where(p => p.CashSessionId == s.Id)
            .Select(p => new { p.Amount, p.PaymentState, p.ChannelId, ChannelName = p.Channel.Name, p.Channel.IsCash }).ToListAsync(token);
        var refunded = await db.Payments.AsNoTracking().Where(p => p.ReversedInSessionId == s.Id && p.Channel.IsCash).SumAsync(p => (decimal?)p.Amount, token) ?? 0m;

        // The cash that came in during the session, less what was handed back for payments reversed in it.
        var cash = received.Where(p => p.IsCash).Sum(p => p.Amount);
        var channels = received.Where(p => p.PaymentState == PaymentStatus.Posted).GroupBy(p => new { p.ChannelId, p.ChannelName, p.IsCash })
            .Select(g => new ChannelTotal(g.Key.ChannelId, g.Key.ChannelName, g.Key.IsCash, g.Count(), g.Sum(p => p.Amount))).OrderByDescending(c => c.Amount).ToList();
        return new SessionDto(s.Id, s.CashierUserId, s.CashierName, s.BusinessDate, s.OpenedAt, s.ClosedAt, s.SessionState.ToString(), s.OpeningFloat,
            received.Count(p => p.PaymentState == PaymentStatus.Posted), cash, refunded, s.OpeningFloat + cash - refunded,
            s.CountedCash, s.Variance, s.Notes, channels);
    }

    // ── At the counter ─────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ConsumerHit>> LookupAsync(string? search, CancellationToken token)
    {
        var text = Text.Clean(search);
        if (text is null || text.Length < 2) return [];
        return await ToHitsAsync(await Matching(text).OrderBy(c => c.AccountNo).Take(HitsPerPage).ToListAsync(token), token);
    }

    public async Task<PagedResult<ConsumerHit>> BrowseAsync(string? search, int page, CancellationToken token)
    {
        page = Math.Clamp(page, 1, 1_000_000);
        var matching = Matching(Text.Clean(search));
        var total = await matching.CountAsync(token);
        var consumers = await matching.OrderBy(c => c.AccountNo).Skip((page - 1) * HitsPerPage).Take(HitsPerPage).ToListAsync(token);
        return new PagedResult<ConsumerHit>(await ToHitsAsync(consumers, token), total, page, HitsPerPage);
    }

    private IQueryable<Consumer> Matching(string? text)
    {
        var consumers = db.Consumers.AsNoTracking();
        return text is null ? consumers : consumers
            .Where(c => c.Name.Contains(text) || c.AccountNo.Contains(text) || db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null && a.Meter.MeterNo.Contains(text)));
    }

    private async Task<IReadOnlyList<ConsumerHit>> ToHitsAsync(List<Consumer> consumers, CancellationToken token)
    {
        var ids = consumers.Select(c => c.Id).ToList();
        var meters = (await db.MeterAssignments.AsNoTracking().Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null).Select(a => new { a.ConsumerId, a.Meter.MeterNo }).ToListAsync(token))
            .GroupBy(m => m.ConsumerId).ToDictionary(g => g.Key, g => g.First().MeterNo);
        var balances = await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId)).GroupBy(l => l.ConsumerId)
            .Select(g => new { Id = g.Key, Balance = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Id, x => x.Balance, token);
        return consumers.Select(c => new ConsumerHit(c.Id, c.AccountNo, c.Name, c.Address, c.ConsumerState.ToString(), meters.GetValueOrDefault(c.Id), balances.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<DueDto> GetDueAsync(Guid consumerId, CancellationToken token)
    {
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var due = await receivables.GetDueAsync(consumerId, token);
        var references = due.OpenItems.Where(i => i.Reference is not null).Select(i => i.Reference!).Distinct().ToList();
        var bills = (await db.Bills.AsNoTracking().Include(b => b.Lines).Where(b => b.ConsumerId == consumerId && b.BillNumber != null && references.Contains(b.BillNumber))
            .ToListAsync(token)).ToLookup(b => b.BillNumber!);
        var ids = due.OpenItems.Select(i => i.LedgerEntryId).ToList();
        var penalties = (await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.Id) && l.Kind == LedgerEntryKind.Penalty).Select(l => l.Id).ToListAsync(token)).ToHashSet();
        var remarks = await BillRemarksBook.LoadAsync(db, [consumerId], token);
        return new DueDto(consumer.Id, consumer.AccountNo, consumer.Name, consumer.Address, consumer.ConsumerState.ToString(), due.Balance, due.AdvanceCredit,
            due.OpenItems.Select(i =>
            {
                var bill = i.Reference is null ? null : bills[i.Reference].FirstOrDefault();
                var early = bill is null ? BillRemarks.None : remarks.For(bill);
                var inTime = early.EarlyUntil >= Today;
                return new OpenItemDto(i.LedgerEntryId, i.Date, i.Description, i.Reference, i.Charged, i.Open, bill?.Id, penalties.Contains(i.LedgerEntryId),
                    inTime ? early.EarlyDiscount : 0m, inTime ? early.EarlyUntil : null);
            }).ToList());
    }

    public async Task<PaymentDto> ReceiveAsync(ReceivePaymentRequest request, CancellationToken token, bool canBackdate = true)
    {
        var key = Text.Optional(request.IdempotencyKey, "The key", 100) ?? throw new RuleException("The payment has no key. Reload the page and try again.");

        // The same attempt again: answer as the first time, take nothing.
        if (await db.Payments.Include(p => p.Allocations).Include(p => p.Consumer).Include(p => p.Channel).FirstOrDefaultAsync(p => p.IdempotencyKey == key, token) is { } earlier)
        {
            if (earlier.ConsumerId != request.ConsumerId || earlier.Amount != request.Amount)
                throw new RuleException("This key was used for a different payment. Reload the page and try again.");
            return await GetPaymentAsync(earlier.Id, token) with { Repeated = true };
        }

        var session = await OpenSessionOfCallerAsync(token) ?? throw new RuleException("Open your cash session before receiving payments.");
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ConsumerId, token) ?? throw new RuleException("Choose the consumer.");
        var channel = await db.PaymentChannels.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ChannelId && c.IsActive, token) ?? throw new RuleException("Choose how the payment is made.");
        if (channel.IsBiller) throw new RuleException($"{channel.Name} payments are uploaded from the Payments page.");

        if (request.Amount <= 0) throw new RuleException("Enter the amount received.");
        if (decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount can have at most two decimals.");
        if (request.Amount > MaxAmount) throw new RuleException("That amount is too large. Check it.");
        var reference = Text.Optional(request.Reference, "The reference", 100);
        if (!channel.IsCash && reference is null) throw new RuleException($"Enter the {channel.Name.ToLowerInvariant()} number or reference.");

        var date = await CheckDateAsync(request.TransactionDate, canBackdate, token);

        var due = await receivables.GetDueAsync(consumer.Id, token);
        var receipt = await numbers.NextAsync(NumberSeriesCodes.OfficialReceipt, token);
        var posted = PaymentPosting.Post(new Payment
        {
            ConsumerId = consumer.Id, CashSessionId = session.Id, ChannelId = channel.Id, TransactionDate = date,
            Amount = request.Amount, ReceiptNumber = receipt, Reference = reference,
            PayorName = Text.Optional(request.PayorName, "The payor", 200), IdempotencyKey = key, ReceivedBy = session.CashierName, ReceivedByUserId = session.CashierUserId,
        }, due.OpenItems, $"Payment · OR {receipt}");
        db.AddRange(posted.Rows);
        // Saved with the payment: a bill it settles early earns its discount now.
        db.LedgerEntries.AddRange(await EarlyPaymentCredits.EarnedByAsync(db, [posted.Entry], token));

        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        catch (DbUpdateException)
        {
            // The same key saved by a request that got there first: return what it stored.
            db.ChangeTracker.Clear();
            if (await db.Payments.AnyAsync(p => p.IdempotencyKey == key, token)) return await ReceiveAsync(request, token, canBackdate);
            throw;
        }
        return await GetPaymentAsync(posted.Payment.Id, token);
    }

    /// <summary>Today unless the location allows backdating (a setting, in days); never a future date.</summary>
    private async Task<DateOnly> CheckDateAsync(DateOnly? requested, bool canBackdate, CancellationToken token)
    {
        var today = Today;
        if (requested is null || requested == today) return today;
        if (requested > today) throw new RuleException("A payment can't be dated in the future.");
        if (!canBackdate) throw new RuleException("Dating a payment before today needs the permission to backdate payments.");
        // A month that was closed stays closed: money can no longer be dated into it.
        var month = requested.Value;
        if (await db.BillingPeriods.AsNoTracking().AnyAsync(p => p.IsLocked && p.Year == month.Year && p.Month == month.Month, token))
            throw new RuleException($"{new DateOnly(month.Year, month.Month, 1):MMMM yyyy} is locked, so a payment can't be dated in it.");

        var raw = await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.BackdatingMaxDays).Select(s => s.Value).FirstOrDefaultAsync(token);
        var maxDays = int.TryParse(raw, out var parsed) ? Math.Max(0, parsed) : 0;
        if (today.DayNumber - requested.Value.DayNumber > maxDays)
            throw new RuleException(maxDays == 0
                ? "Payments are dated today. This location does not allow an earlier date."
                : $"A payment can be dated at most {maxDays} day{(maxDays == 1 ? "" : "s")} back.");
        return requested.Value;
    }

    public async Task<PaymentDto> ReverseAsync(Guid paymentId, ReversePaymentRequest request, CancellationToken token)
    {
        var reason = Text.Required(request.Reason, "The reason", 500);
        var payment = await db.Payments.Include(p => p.Consumer).FirstOrDefaultAsync(p => p.Id == paymentId, token) ?? throw new NotFoundException("The payment");
        // A payment app's payment was never in a drawer, so nothing comes out of one.
        var uploaded = payment.CashSessionId is null;
        var number = uploaded ? payment.ReceiptNumber : $"OR {payment.ReceiptNumber}";
        if (payment.PaymentState == PaymentStatus.Reversed) throw new RuleException($"{number} was already reversed.");

        var session = uploaded ? null : await OpenSessionOfCallerAsync(token) ?? throw new RuleException("Open your cash session first: a refund comes out of your drawer.");

        // The opposite entry, linked to the original: together they drop out of what is owed and what was paid.
        var reversal = new LedgerEntry
        {
            Id = Guid.CreateVersion7(), ConsumerId = payment.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Reversal, Debit = payment.Amount,
            Description = $"Reversal of {number}: {reason}", Reference = payment.ReceiptNumber, ReversesEntryId = payment.LedgerEntryId,
        };
        db.LedgerEntries.Add(reversal);
        db.LedgerEntries.AddRange(await EarlyPaymentCredits.LostByAsync(db, reversal, token));
        payment.PaymentState = PaymentStatus.Reversed;
        payment.ReversedAt = clock.GetUtcNow().UtcDateTime;
        payment.ReversedBy = user.UserId;
        payment.ReversedInSessionId = session?.Id;
        // The app's reference is free again, so the payment can be uploaded for the right account.
        if (uploaded) payment.IdempotencyKey = $"reversed:{payment.Id:N}";
        payment.ReversalReason = reason;
        await uow.CommitChangesAsync("", token);
        return await GetPaymentAsync(paymentId, token);
    }

    public async Task<PaymentDto> UndoReversalAsync(Guid paymentId, UndoReversalRequest request, CancellationToken token)
    {
        var reason = Text.Required(request.Reason, "The reason", 200);
        var payment = await db.Payments.Include(p => p.Channel).FirstOrDefaultAsync(p => p.Id == paymentId, token) ?? throw new NotFoundException("The payment");
        var uploaded = payment.CashSessionId is null;
        var number = uploaded ? payment.ReceiptNumber : $"OR {payment.ReceiptNumber}";
        if (payment.PaymentState != PaymentStatus.Reversed) throw new RuleException($"{number} is not reversed.");

        // The refund leaves the drawer it was taken from. Once that drawer was counted, its figures are final.
        if (payment.Channel.IsCash && payment.ReversedInSessionId is { } drawer && !await db.CashSessions.AnyAsync(s => s.Id == drawer && s.SessionState == CashSessionStatus.Open, token))
            throw new RuleException($"The session {number} was reversed in is closed and its cash was counted, so the reversal can't be undone. Receive the payment again instead.");

        if (uploaded)
        {
            // Reversing freed the app's reference, so it may have been uploaded again since.
            var key = BillerPaymentService.KeyOf(payment.ChannelId, payment.Reference ?? "");
            if (await db.Payments.AsNoTracking().Where(p => p.IdempotencyKey == key).Select(p => p.ReceiptNumber).FirstOrDefaultAsync(token) is { } other)
                throw new RuleException($"{payment.Channel.Name} reference {payment.Reference} was uploaded again as {other}. Reverse that payment first.");
            payment.IdempotencyKey = key;
        }

        // The reversal is itself reversed: both drop out, and the payment's own entry stands again.
        var reversal = await db.LedgerEntries.AsNoTracking().Where(l => l.ReversesEntryId == payment.LedgerEntryId).NotReversed(db).SingleAsync(token);
        var undo = new LedgerEntry
        {
            Id = Guid.CreateVersion7(), ConsumerId = payment.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Reversal, Credit = payment.Amount,
            Description = $"Reversal of {number} undone: {reason}", Reference = payment.ReceiptNumber, ReversesEntryId = reversal.Id,
        };
        db.LedgerEntries.Add(undo);
        db.LedgerEntries.AddRange(await EarlyPaymentCredits.RestoredByAsync(db, undo, token));
        // The ledger and the audit trail keep who reversed it and why.
        payment.PaymentState = PaymentStatus.Posted;
        payment.ReversedAt = null;
        payment.ReversedBy = null;
        payment.ReversedInSessionId = null;
        payment.ReversalReason = null;
        await uow.CommitChangesAsync("", token);
        return await GetPaymentAsync(paymentId, token);
    }

    // ── Reading back ───────────────────────────────────────────────────────────────────────────────

    public async Task<PaymentDto> GetPaymentAsync(Guid paymentId, CancellationToken token)
    {
        var payment = await db.Payments.AsNoTracking().Include(p => p.Allocations).Include(p => p.Consumer).Include(p => p.Channel)
            .FirstOrDefaultAsync(p => p.Id == paymentId, token) ?? throw new NotFoundException("The payment");
        return ToDto(payment, (await receivables.GetDueAsync(payment.ConsumerId, token)).Balance, repeated: false) with { EarlyPaymentCredit = await EarnedAsync(payment, token) };
    }

    /// <summary>The early payment discount of the bills this payment was the last to pay.</summary>
    private async Task<decimal> EarnedAsync(Payment payment, CancellationToken token)
    {
        if (payment.PaymentState != PaymentStatus.Posted) return 0m;
        var paid = payment.Allocations.Select(a => a.LedgerEntryId).ToList();
        var bills = await db.LedgerEntries.AsNoTracking()
            .Where(l => paid.Contains(l.Id) && l.Kind == LedgerEntryKind.Bill && l.Reference != null
                && !db.PaymentAllocations.Any(a => a.LedgerEntryId == l.Id && a.PaymentId != payment.Id && a.Payment.PaymentState == PaymentStatus.Posted && a.Payment.CreatedAt > payment.CreatedAt))
            .Select(l => l.Reference!).ToListAsync(token);
        return await db.LedgerEntries.AsNoTracking()
            .Where(l => l.ConsumerId == payment.ConsumerId && l.Kind == LedgerEntryKind.EarlyPayment && l.Reference != null && bills.Contains(l.Reference)).NotReversed(db)
            .SumAsync(l => l.Credit, token);
    }

    public async Task<PagedResult<PaymentDto>> SearchPaymentsAsync(PaymentQuery query, bool allCashiers, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var q = db.Payments.AsNoTracking().AsQueryable();
        if (!allCashiers) q = q.Where(p => p.ReceivedByUserId == user.UserId);
        if (query.From is { } from) q = q.Where(p => p.TransactionDate >= from);
        if (query.To is { } to) q = q.Where(p => p.TransactionDate <= to);
        if (query.SessionId is { } session) q = q.Where(p => p.CashSessionId == session);
        if (query.ChannelId is { } channel) q = q.Where(p => p.ChannelId == channel);
        if (query.State is { } state) q = q.Where(p => p.PaymentState == state);
        if (Text.Clean(query.Search) is { } search)
            q = q.Where(p => p.Consumer.Name.Contains(search) || p.Consumer.AccountNo.Contains(search) || p.ReceiptNumber.Contains(search) || (p.Reference != null && p.Reference.Contains(search)));

        var total = await q.CountAsync(token);
        var rows = await q.Include(p => p.Consumer).Include(p => p.Channel).Include(p => p.Allocations)
            .OrderByDescending(p => p.TransactionDate).ThenByDescending(p => p.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<PaymentDto>(rows.Select(p => ToDto(p, null, false)).ToList(), total, page, size);
    }

    public async Task<CollectionReport> GetCollectionsAsync(DateOnly from, DateOnly to, CancellationToken token)
    {
        if (to < from) throw new RuleException("The last day can't be before the first.");
        if (to.DayNumber - from.DayNumber > 366) throw new RuleException("Choose at most a year.");
        var rows = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= from && p.TransactionDate <= to)
            .GroupBy(p => new { p.TransactionDate, ChannelName = p.Channel.Name, CashierName = p.ReceivedBy })
            .Select(g => new { g.Key.TransactionDate, g.Key.ChannelName, g.Key.CashierName, N = g.Count(), Amount = g.Sum(p => p.Amount) }).ToListAsync(token);
        var ordered = rows.OrderBy(r => r.TransactionDate).ThenBy(r => r.ChannelName).ThenBy(r => r.CashierName)
            .Select(r => new CollectionRow(r.TransactionDate, r.ChannelName, r.CashierName, r.N, r.Amount)).ToList();
        var byChannel = ordered.GroupBy(r => r.ChannelName).Select(g => new ChannelTotalLite(g.Key, g.Sum(r => r.Count), g.Sum(r => r.Amount))).OrderByDescending(c => c.Amount).ToList();
        return new CollectionReport(from, to, ordered.Sum(r => r.Count), ordered.Sum(r => r.Amount), byChannel, ordered);
    }

    private static PaymentDto ToDto(Payment p, decimal? balanceAfter, bool repeated) =>
        new(p.Id, p.ReceiptNumber, p.ConsumerId, p.Consumer.AccountNo, p.Consumer.Name, p.Channel.Name, p.Channel.IsCash, p.TransactionDate, p.Amount, p.AdvanceAmount,
            p.Reference, p.PayorName, p.PaymentState.ToString(), p.ReceivedBy, p.CreatedAt,
            p.Allocations.Select(a => new AllocationDto(a.Description, a.Amount)).ToList(), balanceAfter, p.ReversedAt, p.ReversalReason, repeated, p.Channel.IsBiller);
}
