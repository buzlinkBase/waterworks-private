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

    /// <summary>Who has a bill past its due date and can be given a notice, or only those asked for.</summary>
    Task<IReadOnlyList<NoticeDto>> GetNoticesAsync(IReadOnlyCollection<Guid>? consumerIds, CancellationToken token);

    /// <summary>The approved orders in the order the crew walks: zone, route, reading order.</summary>
    Task<IReadOnlyList<CrewStop>> GetCrewSheetAsync(CancellationToken token);

    /// <summary>The application form of an order the consumer asked for.</summary>
    Task<ApplicationForm> GetApplicationFormAsync(Guid id, CancellationToken token);

    /// <summary>An order for one consumer, who need not owe anything when they asked for it or broke the rules.</summary>
    Task<OrderDto> CreateForConsumerAsync(Guid consumerId, ConsumerOrderRequest request, CancellationToken token);
    Task<FinalChargePreview> PreviewFinalChargeAsync(Guid id, DateOnly? on, decimal? reading, CancellationToken token);
    Task<OrderDto> RecordVisitAsync(Guid id, VisitRequest request, CancellationToken token);
    Task<OrderDto> UndoReconnectionRequestAsync(Guid id, CancellationToken token);

    /// <summary>For a consumer who was cut before the location used Water Works, so has no order yet.</summary>
    Task<OrderDto> RequestReconnectionForConsumerAsync(Guid consumerId, CancellationToken token);
    Task<OrderDto> ReconnectAsync(Guid id, ReconnectRequest request, CancellationToken token);
}

/// <summary>
/// Cutting and restoring service: the notices, the list of who is past a disconnection date, approval by someone
/// other than the person who listed them, the work order, the crew's visits, the cut (the last usage is charged, the
/// consumer becomes Disconnected and is not billed), the request to reconnect (the fee is charged), and the reconnection once everything is paid.
/// </summary>
public sealed class DisconnectionService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals) : IDisconnectionService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private const string RequestReason = "Consumer's request";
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
        return new DisconnectionRulesDto(Read(SettingKeys.DisconnectionMinAmount), Read(SettingKeys.ReconnectionFee), notice, noDays, await PaymentPromiseService.ReadDaysAheadAsync(db, token));
    }

    public async Task<DisconnectionRulesDto> SaveRulesAsync(DisconnectionRulesDto request, CancellationToken token)
    {
        foreach (var (value, label) in new[] { (request.MinAmount, "The smallest amount"), (request.ReconnectionFee, "The reconnection fee") })
            if (value < 0 || decimal.Round(value, 2) != value) throw new RuleException($"{label} must be 0 or more, with at most two decimals.");

        if (request.NoticeDays is < 0 or > 60) throw new RuleException("The notice period must be between 0 and 60 days.");
        if (request.PromiseDays is < 1 or > PaymentPromiseService.MostDaysAhead) throw new RuleException($"A promise to pay can be allowed 1 to {PaymentPromiseService.MostDaysAhead} days ahead.");
        var noDays = NormaliseNoDays(request.NoDisconnectDays);
        await SetTextAsync(SettingKeys.DisconnectionPromiseDays, request.PromiseDays.ToString(System.Globalization.CultureInfo.InvariantCulture), "How many days ahead a promise to pay can be. The consumer is not listed for disconnection until the day promised has passed.", token);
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

        // Posted bills past their disconnection date, of active consumers who are not already on an order and did not promise to pay by a day still to come.
        var promised = db.PaymentPromises.Where(PaymentPromiseService.HoldsOn(today));
        var bills = await db.Bills.AsNoTracking()
            .Where(b => b.BillState != BillStatus.Draft && b.BillNumber != null && b.DisconnectionDate < today.AddDays(-rules.NoticeDays) && b.Consumer.ConsumerState == ConsumerStatus.Active)
            .Where(b => !holdDisputed || !db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))
            .Where(b => !db.DisconnectionOrders.Any(o => o.ConsumerId == b.ConsumerId && InProgress.Contains(o.OrderState)))
            .Where(b => !promised.Any(p => p.ConsumerId == b.ConsumerId))
            .Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.DisconnectionDate }).ToListAsync(token);
        if (bills.Count == 0) return [];

        var ids = bills.Select(b => b.ConsumerId).Distinct().ToList();
        var rows = await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var dues = rows.GroupBy(r => r.ConsumerId).ToDictionary(g => g.Key, g => (Due: Receivables.Compute(g.Key, g.Select(r => r.Row).ToList()), Rows: g.ToDictionary(r => r.Row.Id, r => r.Row)));
        var consumers = await db.Consumers.AsNoTracking().Include(c => c.Route).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, token);

        // The latest promise of each, when it was not kept.
        var broken = (await PaymentPromiseService.ReadAsync(db, db.PaymentPromises.AsNoTracking().Where(p => ids.Contains(p.ConsumerId) && p.CancelledAt == null), today, token))
            .GroupBy(p => p.ConsumerId).Select(g => g.First()).Where(p => p.Status == "Broken").ToDictionary(p => p.ConsumerId, p => p.PromisedOn);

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
            result.Add(new CandidateDto(c.Id, c.AccountNo, c.Name, c.Address, c.Route.Name, billsOpen.Count, amount, oldest, today.DayNumber - oldest.DayNumber, d.Due.Balance,
                broken.TryGetValue(c.Id, out var day) ? day : null));
        }
        return result.OrderByDescending(c => c.DaysPast).ThenByDescending(c => c.AmountDue).ToList();
    }

    public async Task<IReadOnlyList<OrderDto>> CreateOrdersAsync(CreateOrdersRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to list consumers for disconnection.");
        var wanted = (request.ConsumerIds ?? []).Distinct().ToList();
        if (wanted.Count == 0) throw new RuleException("Choose at least one consumer.");
        var notes = Text.Optional(request.Notes, "The note", 500);

        var today = Today;
        if (await db.PaymentPromises.AsNoTracking().Where(PaymentPromiseService.HoldsOn(today)).Where(p => wanted.Contains(p.ConsumerId)).OrderByDescending(p => p.PromisedOn)
            .Select(p => new { p.Consumer.Name, p.PromisedOn }).FirstOrDefaultAsync(token) is { } held)
            throw new RuleException($"{held.Name} promised to pay by {PaymentPromiseService.Day(held.PromisedOn)}. They can be listed for unpaid bills after that day, or once the promise is cancelled.");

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

    public async Task<OrderDto> CreateForConsumerAsync(Guid consumerId, ConsumerOrderRequest request, CancellationToken token)
    {
        if (request.Reason == DisconnectionReason.UnpaidBills) return (await CreateOrdersAsync(new CreateOrdersRequest([consumerId], request.Notes), token)).Single();
        if (request.Reason is not (DisconnectionReason.ConsumerRequest or DisconnectionReason.Violation)) throw new RuleException("Choose the reason for the disconnection.");

        var userId = user.UserId ?? throw new RuleException("Sign in to make a work order.");
        var consumer = await db.Consumers.FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        if (consumer.ConsumerState != ConsumerStatus.Active) throw new RuleException("Only an active consumer can be disconnected.");
        await EnsureNoOrderAsync(consumerId, token);
        var violation = request.Reason == DisconnectionReason.Violation;
        var notes = violation ? Text.Required(request.Notes, "What the violation is", 500) : Text.Optional(request.Notes, "The note", 500);
        var detail = violation ? null : Text.Optional(request.Detail, "The reason", 150);
        var appliedBy = violation ? null : Text.Optional(request.AppliedBy, "Who applied", 200);
        var wantedOn = violation ? null : request.WantedOn;
        if (wantedOn < Today) throw new RuleException("The day the consumer wants the service cut can't be in the past.");
        var order = new DisconnectionOrder
        {
            Id = Guid.CreateVersion7(), OrderNumber = await numbers.NextAsync(NumberSeriesCodes.WorkOrder, token), ConsumerId = consumerId, Consumer = consumer,
            ReasonKind = request.Reason, Reason = violation ? "Violation" : detail is null ? RequestReason : $"{RequestReason}: {detail}", Notes = notes,
            AppliedBy = appliedBy, WantedOn = wantedOn,
            RequestedByUserId = userId, RequestedBy = user.Name ?? "Unknown", CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.DisconnectionOrders.Add(order);
        await approvals.StartAsync(ApprovalSubjects.From(order), token);
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        return await GetAsync(order.Id, token);
    }

    // ── Printing ───────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<NoticeDto>> GetNoticesAsync(IReadOnlyCollection<Guid>? consumerIds, CancellationToken token)
    {
        var rules = await GetRulesAsync(token);
        var today = Today;
        var holdDisputed = (await Disputes.DisputeService.ReadRulesAsync(db, token)).HoldDisconnection;
        var q = db.Bills.AsNoTracking()
            .Where(b => b.BillState != BillStatus.Draft && b.BillNumber != null && b.DueDate < today && b.Consumer.ConsumerState == ConsumerStatus.Active)
            .Where(b => !holdDisputed || !db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))
            .Where(b => !db.DisconnectionOrders.Any(o => o.ConsumerId == b.ConsumerId && InProgress.Contains(o.OrderState)));
        if (consumerIds is not null) q = q.Where(b => consumerIds.Contains(b.ConsumerId));
        var bills = await q.Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.DueDate, b.DisconnectionDate, b.BillingPeriod.Year, b.BillingPeriod.Month }).ToListAsync(token);
        if (bills.Count == 0) return [];

        var ids = bills.Select(b => b.ConsumerId).Distinct().ToList();
        var ledger = (await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token)).ToLookup(l => l.ConsumerId, l => l.Row);
        var consumers = await db.Consumers.AsNoTracking().Include(c => c.Route).ThenInclude(r => r.Zone).Where(c => ids.Contains(c.Id)).ToListAsync(token);

        var promises = (await db.PaymentPromises.AsNoTracking().Where(PaymentPromiseService.HoldsOn(today)).Where(p => ids.Contains(p.ConsumerId))
            .Select(p => new { p.ConsumerId, p.PromisedOn }).ToListAsync(token)).ToLookup(p => p.ConsumerId, p => p.PromisedOn);

        var result = new List<NoticeDto>();
        foreach (var c in consumers.OrderBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence).ThenBy(c => c.AccountNo))
        {
            var due = Receivables.Compute(c.Id, ledger[c.Id].ToList());
            var kinds = ledger[c.Id].ToDictionary(r => r.Id, r => r.Kind);
            var open = due.OpenItems.Where(i => i.Reference is not null && kinds[i.LedgerEntryId] is LedgerEntryKind.Bill or LedgerEntryKind.Penalty).ToLookup(i => i.Reference!);
            var unpaid = bills.Where(b => b.ConsumerId == c.Id).Select(b => (Bill: b, Open: open[b.BillNumber].Sum(i => i.Open))).Where(x => x.Open > 0).OrderBy(x => x.Bill.DueDate).ToList();
            var amount = unpaid.Sum(x => x.Open);
            if (unpaid.Count == 0 || amount < rules.MinAmount) continue;

            var cut = unpaid.Min(x => x.Bill.DisconnectionDate).AddDays(rules.NoticeDays + 1);
            if (cut < today) cut = today;
            foreach (var day in promises[c.Id]) if (cut <= day) cut = day.AddDays(1);
            for (var i = 0; i < 366 && IsNoDisconnectDay(cut, rules.NoDisconnectDays); i++) cut = cut.AddDays(1);
            result.Add(new NoticeDto(c.Id, c.AccountNo, c.Name, c.Address, c.Route.Name,
                unpaid.Select(x => new NoticeBill(x.Bill.BillNumber, new DateOnly(x.Bill.Year, x.Bill.Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), x.Bill.DueDate, x.Open)).ToList(),
                amount, due.Balance, cut));
        }
        return result;
    }

    public async Task<IReadOnlyList<CrewStop>> GetCrewSheetAsync(CancellationToken token)
    {
        var orders = await db.DisconnectionOrders.AsNoTracking().Include(o => o.Consumer).ThenInclude(c => c.Route).ThenInclude(r => r.Zone)
            .Where(o => o.OrderState == DisconnectionStatus.Approved && o.Consumer.ConsumerState == ConsumerStatus.Active).ToListAsync(token);
        var stops = new List<CrewStop>();
        foreach (var o in orders.OrderBy(o => o.Consumer.Route.Zone.SortOrder).ThenBy(o => o.Consumer.Route.Zone.Name).ThenBy(o => o.Consumer.Route.SortOrder).ThenBy(o => o.Consumer.Route.Name).ThenBy(o => o.Consumer.Sequence).ThenBy(o => o.Consumer.AccountNo))
        {
            var c = o.Consumer;
            var charge = await FinalCharge.WorkOutAsync(db, c, Today, null, token);
            decimal? overdue = o.ReasonKind == DisconnectionReason.UnpaidBills ? await OverdueNowAsync(c.Id, token) : null;
            stops.Add(new CrewStop(o.OrderNumber, c.AccountNo, c.Name, c.Address, c.ContactNo, c.Route.Zone.Name, c.Route.Name, charge.Meter?.Meter.MeterNo,
                charge.NeedsReading ? charge.LastReading : null, ApprovalSubjects.ReasonOf(o), overdue, overdue <= 0, o.Notes));
        }
        return stops;
    }

    public async Task<ApplicationForm> GetApplicationFormAsync(Guid id, CancellationToken token)
    {
        var o = await LoadAsync(id, false, token);
        if (o.ReasonKind != DisconnectionReason.ConsumerRequest) throw new RuleException("Only a consumer's own request has an application form.");
        // The meter that was cut, or the one in use now.
        var meterNo = await db.MeterAssignments.AsNoTracking()
            .Where(a => a.ConsumerId == o.ConsumerId && (o.MeterAssignmentId == null ? a.ToDate == null : a.Id == o.MeterAssignmentId))
            .Select(a => a.Meter.MeterNo).FirstOrDefaultAsync(token);
        var reason = o.Reason.StartsWith($"{RequestReason}: ", StringComparison.Ordinal) ? o.Reason[(RequestReason.Length + 2)..] : null;
        var approved = o.OrderState is not (DisconnectionStatus.Pending or DisconnectionStatus.Rejected or DisconnectionStatus.Cancelled);
        return new ApplicationForm(o.OrderNumber, LocalClock.DateOf(o.CreatedAt), o.Consumer.Name, o.Consumer.AccountNo, o.Consumer.Address, o.Consumer.ContactNo, meterNo,
            reason, o.WantedOn, o.AppliedBy, await BalanceAsync(o.ConsumerId, token), o.RequestedBy, approved ? o.DecidedBy : null);
    }

    // ── Orders ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<OrderDto>> SearchAsync(OrderQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = Query(false);
        if (Text.Clean(query.Search) is { } search) q = q.Where(o => o.Consumer.Name.Contains(search) || o.Consumer.AccountNo.Contains(search) || o.OrderNumber.Contains(search));
        if (query.ConsumerId is { } only) q = q.Where(o => o.ConsumerId == only);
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
        // Once paid there is nothing to decide, so it need not wait for whoever listed the consumer.
        var paid = o.ReasonKind == DisconnectionReason.UnpaidBills && await OverdueNowAsync(o.ConsumerId, token) <= 0;
        if (o.RequestedByUserId != user.UserId && !paid) throw new RuleException("Only the person who listed the consumer can cancel the order.");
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
        await EnsureMonthOpenAsync(on, token);
        var consumer = await db.Consumers.FirstAsync(c => c.Id == o.ConsumerId, token);
        if (consumer.ConsumerState != ConsumerStatus.Active) throw new RuleException($"This account is {consumer.ConsumerState.ToString().ToLowerInvariant()}, so there is no service to cut.");
        var unpaid = o.ReasonKind == DisconnectionReason.UnpaidBills;
        if (unpaid && IsNoDisconnectDay(on, (await GetRulesAsync(token)).NoDisconnectDays))
            throw new RuleException($"Service is not cut on {on:dddd, MMMM d, yyyy}. It is on this location's no-disconnect list.");

        if (on < o.WantedOn) throw new RuleException($"The consumer asked to keep the service until {o.WantedOn:MMMM d, yyyy}, so it can't be cut before then.");

        // Paid in the meantime: the service stays on. The order is cancelled by the crew's refusal, not by silence.
        if (unpaid && await OverdueNowAsync(o.ConsumerId, token) <= 0) throw new RuleException("This consumer has paid what was overdue. Cancel the order instead of cutting the service.");

        await ChargeLastUsageAsync(o, consumer, on, request, token);
        consumer.ConsumerState = ConsumerStatus.Disconnected;
        o.OrderState = DisconnectionStatus.Disconnected;
        o.DisconnectedOn = on; o.DisconnectedBy = user.Name ?? "Unknown"; o.FinalReading = request.FinalReading;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>
    /// Charges the water used since the last bill, and takes back the readings and draft bills this replaces. A meter that
    /// can't be read charges nothing now: the readings are still taken back, so the first bill after the reconnection
    /// counts from the last bill.
    /// </summary>
    private async Task ChargeLastUsageAsync(DisconnectionOrder o, Consumer consumer, DateOnly on, DisconnectRequest request, CancellationToken token)
    {
        var charge = await FinalCharge.WorkOutAsync(db, consumer, on, request.FinalReading, token);
        if (charge.NeedsReading && request.FinalReading is null)
            o.UnreadableReason = Text.Optional(request.UnreadableReason, "The reason", 200) ?? throw new RuleException("Enter the meter reading, or say why the meter could not be read.");
        if (!charge.NeedsReading) return;

        if (request.FinalReading is not null) o.MeterAssignmentId = charge.Meter!.Id;
        o.FinalUsage = charge.Usage; o.FinalCharge = charge.Amount;
        o.FinalChargeDetail = charge.Detail is { Length: > 2000 } d ? d[..2000] : charge.Detail;
        if (charge.Amount > 0)
        {
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = consumer.Id, EntryDate = on, Kind = LedgerEntryKind.Bill, Reference = o.OrderNumber, Debit = charge.Amount,
                Description = $"Last usage before disconnection, {charge.From:0.###} to {request.FinalReading:0.###} ({charge.Usage:0.###} m³)",
            };
            db.LedgerEntries.Add(entry);
            o.FinalChargeEntryId = entry.Id;
        }

        await charge.TakeBackCoveredAsync(db, consumer.Id,
            request.FinalReading is null ? $"Not billed before disconnection {o.OrderNumber}. Counted in the next bill." : $"Charged at disconnection {o.OrderNumber}.",
            user.UserId, clock.GetUtcNow().UtcDateTime, token);
    }

    public async Task<FinalChargePreview> PreviewFinalChargeAsync(Guid id, DateOnly? on, decimal? reading, CancellationToken token)
    {
        var o = await LoadAsync(id, false, token);
        var consumer = await db.Consumers.AsNoTracking().FirstAsync(c => c.Id == o.ConsumerId, token);
        var charge = await FinalCharge.WorkOutAsync(db, consumer, on ?? Today, reading, token);
        return new FinalChargePreview(charge.NeedsReading, charge.Meter?.Meter.MeterNo, charge.From, charge.LastReading, charge.Usage,
            charge.Computation?.Lines.Select(l => new FinalChargeLine(l.Description, l.Amount)).ToList() ?? [], charge.Amount, await BalanceAsync(o.ConsumerId, token) + charge.Amount);
    }

    public async Task<OrderDto> RecordVisitAsync(Guid id, VisitRequest request, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Approved) throw new RuleException("A visit is recorded on an approved order that is not carried out yet.");
        var on = request.On ?? Today;
        if (on > Today) throw new RuleException("The visit can't be dated in the future.");
        if (!Enum.IsDefined(request.Result)) throw new RuleException("Choose what happened at the visit.");
        var note = request.Result == VisitResult.Other ? Text.Required(request.Note, "The note", 500) : Text.Optional(request.Note, "The note", 500);
        db.DisconnectionVisits.Add(new DisconnectionVisit { Id = Guid.CreateVersion7(), OrderId = o.Id, VisitedOn = on, Result = request.Result, Note = note, RecordedBy = user.Name ?? "Unknown" });
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> RequestReconnectionAsync(Guid id, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Disconnected) throw new RuleException("Only a disconnected consumer can ask to be reconnected.");
        EnsureStillCut(o.Consumer);
        await AskAsync(o, token);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> RequestReconnectionForConsumerAsync(Guid consumerId, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to ask for a reconnection.");
        var consumer = await db.Consumers.FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        if (consumer.ConsumerState != ConsumerStatus.Disconnected) throw new RuleException("Only a disconnected consumer can ask to be reconnected.");
        await EnsureNoOrderAsync(consumerId, token);
        var o = new DisconnectionOrder
        {
            Id = Guid.CreateVersion7(), OrderNumber = await numbers.NextAsync(NumberSeriesCodes.WorkOrder, token), ConsumerId = consumerId,
            ReasonKind = DisconnectionReason.AlreadyDisconnected, Reason = "Disconnected before Water Works", RequestedByUserId = userId, RequestedBy = user.Name ?? "Unknown",
        };
        db.DisconnectionOrders.Add(o);
        await AskAsync(o, token);
        await SaveAsync(token);
        return await GetAsync(o.Id, token);
    }

    /// <summary>Charges the fee, if there is one, and moves the order to waiting for payment and the crew.</summary>
    private async Task AskAsync(DisconnectionOrder o, CancellationToken token)
    {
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
        o.ReconnectionRequestedAt = clock.GetUtcNow().UtcDateTime;
        o.OrderState = DisconnectionStatus.Reconnecting;
    }

    public async Task<OrderDto> UndoReconnectionRequestAsync(Guid id, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Reconnecting) throw new RuleException("There is no reconnection request to undo.");
        if (o.ReconnectionFeeEntryId is { } feeId)
        {
            if (await db.PaymentAllocations.AnyAsync(a => a.LedgerEntryId == feeId && a.Payment.PaymentState == PaymentStatus.Posted, token))
                throw new RuleException("The reconnection fee was already paid. Reverse that payment first, or reconnect the consumer.");
            db.LedgerEntries.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = o.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Reversal,
                Description = "Reconnection fee cancelled: the request was undone", Reference = o.OrderNumber, Credit = o.ReconnectionFee, ReversesEntryId = feeId,
            });
        }
        o.ReconnectionFee = 0; o.ReconnectionFeeEntryId = null; o.ReconnectionRequestedBy = null; o.ReconnectionRequestedAt = null;
        o.OrderState = DisconnectionStatus.Disconnected;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<OrderDto> ReconnectAsync(Guid id, ReconnectRequest request, CancellationToken token)
    {
        var o = await LoadAsync(id, true, token);
        if (o.OrderState != DisconnectionStatus.Reconnecting) throw new RuleException("Ask for the reconnection first; the service is restored once it is paid.");
        EnsureStillCut(o.Consumer);
        var balance = await BalanceAsync(o.ConsumerId, token);
        if (balance > 0) throw new RuleException($"{balance:N2} is still unpaid. The service is restored once everything owed, with the reconnection fee, is paid.");
        var on = request.On ?? Today;
        if (on > Today) throw new RuleException("The reconnection can't be dated in the future.");
        if (on < o.DisconnectedOn) throw new RuleException("The reconnection can't be before the disconnection.");

        var consumer = await db.Consumers.FirstAsync(c => c.Id == o.ConsumerId, token);
        consumer.ConsumerState = ConsumerStatus.Active;
        o.OrderState = DisconnectionStatus.Reconnected;
        o.ReconnectedOn = on; o.ReconnectedBy = user.Name ?? "Unknown";
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    private void Decide(DisconnectionOrder o, DisconnectionStatus state, string? reason)
    {
        o.OrderState = state; o.DecidedBy = user.Name ?? "Unknown"; o.DecidedAt = clock.GetUtcNow().UtcDateTime; o.DecisionReason = reason;
    }

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this order. Refresh and try again."); }
    }

    private static void EnsureStillCut(Consumer consumer)
    {
        if (consumer.ConsumerState != ConsumerStatus.Disconnected) throw new RuleException($"This account is {consumer.ConsumerState.ToString().ToLowerInvariant()}, not disconnected.");
    }

    private async Task EnsureNoOrderAsync(Guid consumerId, CancellationToken token)
    {
        if (await db.DisconnectionOrders.Where(o => o.ConsumerId == consumerId && InProgress.Contains(o.OrderState)).Select(o => o.OrderNumber).FirstOrDefaultAsync(token) is { } number)
            throw new RuleException($"This consumer is already on order {number}.");
    }

    private async Task EnsureMonthOpenAsync(DateOnly date, CancellationToken token)
    {
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == date.Year && p.Month == date.Month, token))
            throw new RuleException($"{date.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is locked, so the disconnection can't be dated in it.");
    }

    /// <summary>What is still overdue for a consumer who is on an order (the list leaves them out, so it is worked out directly).</summary>
    private async Task<decimal> OverdueNowAsync(Guid consumerId, CancellationToken token)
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
        var q = db.DisconnectionOrders.Include(o => o.Consumer).Include(o => o.Visits).AsQueryable();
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
        var overdue = new Dictionary<Guid, decimal>();
        foreach (var o in orders.Where(o => o.ReasonKind == DisconnectionReason.UnpaidBills && o.OrderState is DisconnectionStatus.Pending or DisconnectionStatus.Approved))
            overdue[o.Id] = await OverdueNowAsync(o.ConsumerId, token);
        return orders.Select(o => new OrderDto(
            o.Id, o.OrderNumber, o.ConsumerId, o.Consumer.AccountNo, o.Consumer.Name, o.Consumer.Address, o.OrderState.ToString(), o.Reason, o.AmountDue, o.OverdueBills,
            o.Notes, o.RequestedBy, o.CreatedAt, o.RequestedByUserId == user.UserId, o.DecidedBy, o.DecidedAt, o.DecisionReason,
            o.DisconnectedOn, o.DisconnectedBy, o.FinalReading, o.ReconnectionFee, o.ReconnectedOn, o.ReconnectedBy, balances.GetValueOrDefault(o.ConsumerId), infos.GetValueOrDefault(o.Id),
            o.ReasonKind.ToString(), o.Consumer.ConsumerState.ToString(), overdue.TryGetValue(o.Id, out var late) ? late : null,
            o.UnreadableReason, o.FinalUsage, o.FinalCharge, o.FinalChargeDetail, o.ReconnectionRequestedBy, o.ReconnectionRequestedAt,
            o.Visits.OrderBy(v => v.VisitedOn).ThenBy(v => v.CreatedAt).Select(v => new VisitDto(v.Id, v.VisitedOn, v.Result.ToString(), v.Note, v.RecordedBy)).ToList(),
            o.AppliedBy, o.WantedOn)).ToList();
    }
}
