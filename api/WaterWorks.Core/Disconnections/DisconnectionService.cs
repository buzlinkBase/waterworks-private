using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Disconnections;

public interface IDisconnectionService
{
    Task<DisconnectionRulesDto> GetRulesAsync(CancellationToken token);
    Task<DisconnectionRulesDto> SaveRulesAsync(DisconnectionRulesDto request, CancellationToken token);

    Task<IReadOnlyList<CandidateDto>> GetCandidatesAsync(CancellationToken token);
    Task<IReadOnlyList<OrderDto>> CreateOrdersAsync(CreateOrdersRequest request, CancellationToken token);

    Task<PagedResult<OrderDto>> SearchAsync(OrderQuery query, CancellationToken token);
    Task<OrderDto> GetAsync(Guid id, CancellationToken token);
    Task<OrderDto> ApproveAsync(Guid id, CancellationToken token, string? note = null);
    Task<OrderDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token);
    Task<OrderDto> CancelAsync(Guid id, CancellationToken token);
    Task<OrderDto> DisconnectAsync(Guid id, DisconnectRequest request, CancellationToken token);
    Task<OrderDto> RequestReconnectionAsync(Guid id, CancellationToken token);
    Task<OrderDto> ReconnectAsync(Guid id, ReconnectRequest request, CancellationToken token);
}

/// <summary>
/// Cutting and restoring service for unpaid bills: the list of who is past a disconnection date, approval by someone
/// other than the person who listed them, the work order, the cut (the consumer becomes Disconnected and is not billed),
/// the request to reconnect (the fee is charged), and the reconnection once everything is paid.
/// </summary>
public sealed class DisconnectionService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals) : IDisconnectionService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private static readonly DisconnectionStatus[] InProgress =
        [DisconnectionStatus.Pending, DisconnectionStatus.Approved, DisconnectionStatus.Disconnected, DisconnectionStatus.Reconnecting];

    private DateOnly Today => LocalClock.Today(clock);

    // ── Rules ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<DisconnectionRulesDto> GetRulesAsync(CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking()
            .Where(s => s.Key == SettingKeys.DisconnectionMinAmount || s.Key == SettingKeys.ReconnectionFee || s.Key == SettingKeys.DisconnectionNoticeDays || s.Key == SettingKeys.DisconnectionNoDays).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        decimal Read(string key) => decimal.TryParse(values.GetValueOrDefault(key), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Max(0, v) : 0;
        var notice = int.TryParse(values.GetValueOrDefault(SettingKeys.DisconnectionNoticeDays), out var n) ? Math.Clamp(n, 0, 60) : 0;
        var noDays = string.IsNullOrWhiteSpace(values.GetValueOrDefault(SettingKeys.DisconnectionNoDays)) ? null : values[SettingKeys.DisconnectionNoDays];
        return new DisconnectionRulesDto(Read(SettingKeys.DisconnectionMinAmount), Read(SettingKeys.ReconnectionFee), notice, noDays);
    }

    public async Task<DisconnectionRulesDto> SaveRulesAsync(DisconnectionRulesDto request, CancellationToken token)
    {
        foreach (var (value, label) in new[] { (request.MinAmount, "The smallest amount"), (request.ReconnectionFee, "The reconnection fee") })
            if (value < 0 || decimal.Round(value, 2) != value) throw new RuleException($"{label} must be 0 or more, with at most two decimals.");

        if (request.NoticeDays is < 0 or > 60) throw new RuleException("The notice period must be between 0 and 60 days.");
        var noDays = NormaliseNoDays(request.NoDisconnectDays);
        await SetTextAsync(SettingKeys.DisconnectionNoticeDays, request.NoticeDays.ToString(), "Days after a bill's disconnection date before a consumer may be listed for disconnection (the notice period).", token);
        await SetTextAsync(SettingKeys.DisconnectionNoDays, noDays ?? "", "Weekdays and dates on which service is not cut, comma separated (for example Sat, Sun, 2026-12-25).", token);
        await SetAsync(SettingKeys.DisconnectionMinAmount, request.MinAmount, "A consumer is listed for disconnection only when the overdue amount is at least this. 0 = any overdue amount.", token);
        await SetAsync(SettingKeys.ReconnectionFee, request.ReconnectionFee, "The fee charged when a disconnected consumer asks to be reconnected. 0 = none.", token);
        await uow.CommitChangesAsync("", token);
        return await GetRulesAsync(token);
    }

    private async Task SetTextAsync(string key, string text, string description, CancellationToken token)
    {
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == key, token);
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = text, Description = description });
        else setting.Value = text;
    }

    private static readonly string[] DayNames = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    /// <summary>Checks the list and writes it the same way every time: weekdays as Mon..Sun, dates as yyyy-MM-dd.</summary>
    internal static string? NormaliseNoDays(string? list)
    {
        var parts = (list ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var result = new List<string>();
        foreach (var part in parts)
        {
            var day = DayNames.FirstOrDefault(d => part.Equals(d, StringComparison.OrdinalIgnoreCase) || part.Equals(Enum.GetNames<DayOfWeek>()[Array.IndexOf(DayNames, d)], StringComparison.OrdinalIgnoreCase));
            if (day is not null) result.Add(day);
            else if (DateOnly.TryParseExact(part, "yyyy-MM-dd", out var date)) result.Add(date.ToString("yyyy-MM-dd"));
            else throw new RuleException($"\"{part}\" is not a weekday (Sat) or a date (2026-12-25).");
        }
        return result.Count == 0 ? null : string.Join(", ", result.Distinct());
    }

    internal static bool IsNoDisconnectDay(DateOnly date, string? list) =>
        !string.IsNullOrWhiteSpace(list) && list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(p => p == DayNames[(int)date.DayOfWeek] || p == date.ToString("yyyy-MM-dd"));

    private async Task SetAsync(string key, decimal value, string description, CancellationToken token)
    {
        var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == key, token);
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = text, Description = description });
        else setting.Value = text;
    }

    // ── The list ───────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CandidateDto>> GetCandidatesAsync(CancellationToken token)
    {
        var rules = await GetRulesAsync(token);
        var today = Today;
        var holdDisputed = (await Disputes.DisputeService.ReadRulesAsync(db, token)).HoldDisconnection;

        // Posted bills past their disconnection date, of active consumers who are not already on an order.
        var bills = await db.Bills.AsNoTracking()
            .Where(b => b.BillState != BillStatus.Draft && b.BillNumber != null && b.DisconnectionDate < today.AddDays(-rules.NoticeDays) && b.Consumer.ConsumerState == ConsumerStatus.Active)
            .Where(b => !holdDisputed || !db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))
            .Where(b => !db.DisconnectionOrders.Any(o => o.ConsumerId == b.ConsumerId && InProgress.Contains(o.OrderState)))
            .Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.DisconnectionDate }).ToListAsync(token);
        if (bills.Count == 0) return [];

        var ids = bills.Select(b => b.ConsumerId).Distinct().ToList();
        var rows = await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var dues = rows.GroupBy(r => r.ConsumerId).ToDictionary(g => g.Key, g => (Due: Receivables.Compute(g.Key, g.Select(r => r.Row).ToList()), Rows: g.ToDictionary(r => r.Row.Id, r => r.Row)));
        var consumers = await db.Consumers.AsNoTracking().Include(c => c.Route).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, token);

        var result = new List<CandidateDto>();
        foreach (var group in bills.GroupBy(b => b.ConsumerId))
        {
            if (!dues.TryGetValue(group.Key, out var d)) continue;
            var byNumber = group.ToDictionary(b => b.BillNumber, b => b.DisconnectionDate);
            // What is still open on those bills, and on the penalties charged against them.
            var overdue = d.Due.OpenItems.Where(i => i.Reference is { } r && byNumber.ContainsKey(r) && d.Rows[i.LedgerEntryId].Kind is LedgerEntryKind.Bill or LedgerEntryKind.Penalty).ToList();
            var amount = overdue.Sum(i => i.Open);
            if (amount <= 0 || amount < rules.MinAmount) continue;

            var billsOpen = overdue.Select(i => i.Reference!).Distinct().ToList();
            var oldest = billsOpen.Min(n => byNumber[n]);
            var c = consumers[group.Key];
            result.Add(new CandidateDto(c.Id, c.AccountNo, c.Name, c.Address, c.Route.Name, billsOpen.Count, amount, oldest, today.DayNumber - oldest.DayNumber, d.Due.Balance));
        }
        return result.OrderByDescending(c => c.DaysPast).ThenByDescending(c => c.AmountDue).ToList();
    }

    public async Task<IReadOnlyList<OrderDto>> CreateOrdersAsync(CreateOrdersRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to list consumers for disconnection.");
        var wanted = (request.ConsumerIds ?? []).Distinct().ToList();
        if (wanted.Count == 0) throw new RuleException("Choose at least one consumer.");
        var notes = Text.Optional(request.Notes, "The note", 500);

        var candidates = (await GetCandidatesAsync(token)).ToDictionary(c => c.ConsumerId);
        var missing = wanted.Where(id => !candidates.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            throw new RuleException(missing.Count == 1
                ? "That consumer is not overdue any more, or is already on an order. Refresh the list."
                : $"{missing.Count} of the consumers are not overdue any more, or are already on an order. Refresh the list.");

        var orders = new List<DisconnectionOrder>();
        foreach (var id in wanted)
        {
            var c = candidates[id];
            orders.Add(new DisconnectionOrder
            {
                Id = Guid.CreateVersion7(), OrderNumber = await numbers.NextAsync(NumberSeriesCodes.WorkOrder, token), ConsumerId = id, AmountDue = c.AmountDue,
                OverdueBills = c.OverdueBills, Notes = notes, RequestedByUserId = userId, RequestedBy = user.Name ?? "Unknown",
            });
        }
        db.DisconnectionOrders.AddRange(orders);
        var listed = orders.Select(o => o.ConsumerId).ToList();
        var consumers = await db.Consumers.Where(c => listed.Contains(c.Id)).ToDictionaryAsync(c => c.Id, token);
        foreach (var order in orders)
        {
            order.CreatedAt = clock.GetUtcNow().UtcDateTime;
            order.Consumer = consumers[order.ConsumerId];
            await approvals.StartAsync(ApprovalSubjects.From(order), token);
        }
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }

        var ids = orders.Select(o => o.Id).ToList();
        var made = await Query(false).Where(o => ids.Contains(o.Id)).OrderBy(o => o.OrderNumber).ToListAsync(token);
        return await ToDtosAsync(made, token);
    }

    // ── Orders ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<OrderDto>> SearchAsync(OrderQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = Query(false);
        if (Text.Clean(query.Search) is { } search) q = q.Where(o => o.Consumer.Name.Contains(search) || o.Consumer.AccountNo.Contains(search) || o.OrderNumber.Contains(search));
        if (query.Status is { Length: > 0 } status)
        {
            if (status == "Open") q = q.Where(o => InProgress.Contains(o.OrderState));
            else { var s = Enum.Parse<DisconnectionStatus>(status); q = q.Where(o => o.OrderState == s); }
        }
        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(o => o.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<OrderDto>(await ToDtosAsync(rows, token), total, page, size);
    }

    public async Task<OrderDto> GetAsync(Guid id, CancellationToken token) => (await ToDtosAsync([await LoadAsync(id, false, token)], token)).Single();

    public async Task<OrderDto> ApproveAsync(Guid id, CancellationToken token, string? note = null)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Pending) throw new RuleException("Only a pending order can be approved.");
        var result = await approvals.ApproveAsync(ApprovalSubjects.From(o), note, token);
        if (result.Final) Decide(o, DisconnectionStatus.Approved, null);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState is not (DisconnectionStatus.Pending or DisconnectionStatus.Approved)) throw new RuleException("Only an order that is not carried out yet can be rejected.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        if (o.OrderState == DisconnectionStatus.Pending) await approvals.DeclineAsync(ApprovalSubjects.From(o), reason, token);
        Decide(o, DisconnectionStatus.Rejected, reason);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> CancelAsync(Guid id, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState is not (DisconnectionStatus.Pending or DisconnectionStatus.Approved)) throw new RuleException("Only an order that is not carried out yet can be cancelled.");
        if (o.RequestedByUserId != user.UserId) throw new RuleException("Only the person who listed the consumer can cancel the order.");
        o.OrderState = DisconnectionStatus.Cancelled;
        await approvals.CancelAsync(ApprovalType.Disconnection, o.Id, token);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> DisconnectAsync(Guid id, DisconnectRequest request, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Approved) throw new RuleException("Only an approved order can be carried out.");
        var on = request.On ?? Today;
        if (on > Today) throw new RuleException("The disconnection can't be dated in the future.");
        if (request.FinalReading is < 0) throw new RuleException("The reading can't be negative.");
        if (IsNoDisconnectDay(on, (await GetRulesAsync(token)).NoDisconnectDays))
            throw new RuleException($"Service is not cut on {on:dddd, MMMM d, yyyy}. It is on this location's no-disconnect list.");

        // Paid in the meantime: the service stays on. The order is cancelled by the crew's refusal, not by silence.
        var overdue = (await GetCandidatesForOrderAsync(o.ConsumerId, token));
        if (overdue <= 0) throw new RuleException("This consumer has paid what was overdue. Cancel the order instead of cutting the service.");

        var consumer = await db.Consumers.FirstAsync(c => c.Id == o.ConsumerId, token);
        consumer.ConsumerState = ConsumerStatus.Disconnected;
        o.OrderState = DisconnectionStatus.Disconnected;
        o.DisconnectedOn = on; o.DisconnectedBy = user.Name ?? "Unknown"; o.FinalReading = request.FinalReading;
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> RequestReconnectionAsync(Guid id, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Disconnected) throw new RuleException("Only a disconnected consumer can ask to be reconnected.");
        var fee = (await GetRulesAsync(token)).ReconnectionFee;

        if (fee > 0)
        {
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = o.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Fee,
                Description = "Reconnection fee", Reference = o.OrderNumber, Debit = fee,
            };
            db.LedgerEntries.Add(entry);
            o.ReconnectionFeeEntryId = entry.Id;
        }
        o.ReconnectionFee = fee;
        o.ReconnectionRequestedBy = user.Name ?? "Unknown";
        o.OrderState = DisconnectionStatus.Reconnecting;
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> ReconnectAsync(Guid id, ReconnectRequest request, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Reconnecting) throw new RuleException("Ask for the reconnection first; the service is restored once it is paid.");
        var balance = await BalanceAsync(o.ConsumerId, token);
        if (balance > 0) throw new RuleException($"{balance:N2} is still unpaid. The service is restored once everything owed, with the reconnection fee, is paid.");
        var on = request.On ?? Today;
        if (on > Today) throw new RuleException("The reconnection can't be dated in the future.");

        var consumer = await db.Consumers.FirstAsync(c => c.Id == o.ConsumerId, token);
        consumer.ConsumerState = ConsumerStatus.Active;
        o.OrderState = DisconnectionStatus.Reconnected;
        o.ReconnectedOn = on; o.ReconnectedBy = user.Name ?? "Unknown";
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    private void Decide(DisconnectionOrder o, DisconnectionStatus state, string? reason)
    {
        o.OrderState = state; o.DecidedBy = user.Name ?? "Unknown"; o.DecidedAt = clock.GetUtcNow().UtcDateTime; o.DecisionReason = reason;
    }

    /// <summary>What is still overdue for a consumer who is on an order (the list leaves them out, so it is worked out directly).</summary>
    private async Task<decimal> GetCandidatesForOrderAsync(Guid consumerId, CancellationToken token)
    {
        var today = Today;
        var numbers = await db.Bills.AsNoTracking().Where(b => b.ConsumerId == consumerId && b.BillState != BillStatus.Draft && b.BillNumber != null && b.DisconnectionDate < today)
            .Select(b => b.BillNumber!).ToListAsync(token);
        if (numbers.Count == 0) return 0;
        var rows = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == consumerId)
            .Select(l => new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId)).ToListAsync(token);
        var kinds = rows.ToDictionary(r => r.Id, r => r.Kind);
        return Receivables.Compute(consumerId, rows).OpenItems.Where(i => i.Reference is { } r && numbers.Contains(r) && kinds[i.LedgerEntryId] is LedgerEntryKind.Bill or LedgerEntryKind.Penalty).Sum(i => i.Open);
    }

    private async Task<decimal> BalanceAsync(Guid consumerId, CancellationToken token) =>
        await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == consumerId).SumAsync(l => l.Debit - l.Credit, token);

    private IQueryable<DisconnectionOrder> Query(bool tracking)
    {
        var q = db.DisconnectionOrders.Include(o => o.Consumer).AsQueryable();
        return tracking ? q : q.AsNoTracking();
    }

    private async Task<DisconnectionOrder> LoadAsync(Guid id, bool tracking, CancellationToken token) =>
        await Query(tracking).FirstOrDefaultAsync(o => o.Id == id, token) ?? throw new NotFoundException("The order");

    private async Task<IReadOnlyList<OrderDto>> ToDtosAsync(IReadOnlyList<DisconnectionOrder> orders, CancellationToken token)
    {
        var ids = orders.Select(o => o.ConsumerId).Distinct().ToList();
        var balances = await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId)).GroupBy(l => l.ConsumerId)
            .Select(g => new { Id = g.Key, Balance = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Id, x => x.Balance, token);
        var infos = await approvals.DescribeAsync(orders.Where(o => o.OrderState == DisconnectionStatus.Pending).Select(ApprovalSubjects.From).ToList(), token);
        return orders.Select(o => new OrderDto(
            o.Id, o.OrderNumber, o.ConsumerId, o.Consumer.AccountNo, o.Consumer.Name, o.Consumer.Address, o.OrderState.ToString(), o.Reason, o.AmountDue, o.OverdueBills,
            o.Notes, o.RequestedBy, o.CreatedAt, o.RequestedByUserId == user.UserId, o.DecidedBy, o.DecidedAt, o.DecisionReason,
            o.DisconnectedOn, o.DisconnectedBy, o.FinalReading, o.ReconnectionFee, o.ReconnectedOn, o.ReconnectedBy, balances.GetValueOrDefault(o.ConsumerId), infos.GetValueOrDefault(o.Id))).ToList();
    }
}
