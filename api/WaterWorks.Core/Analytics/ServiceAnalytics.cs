using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>New connections, and service cut and restored.</summary>
internal sealed class ServiceAnalytics(WaterWorksContext db, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private static readonly ApplicationStatus[] Waiting = [ApplicationStatus.Applied, ApplicationStatus.Inspected, ApplicationStatus.Approved, ApplicationStatus.Installed];

    private sealed record Application(Guid Id, string Number, string Name, ApplicationStatus State, DateOnly AppliedOn, DateOnly? ConnectedOn, DateOnly? TurnedDownOn, Guid? ConsumerId,
        (string, string) ByZone, (string, string) ByClassification, decimal Fees, IReadOnlyList<(string Name, decimal Amount)> FeeLines)
    {
        public decimal? Days => ConnectedOn is { } day ? day.DayNumber - AppliedOn.DayNumber : null;
    }
    private sealed record Order(Guid Id, string Number, Guid ConsumerId, DisconnectionReason Reason, DisconnectionStatus State, DateOnly? CutOn, DateOnly? BackOn, decimal AmountDue)
    {
        public decimal? Days => CutOn is { } cut && BackOn is { } back ? back.DayNumber - cut.DayNumber : null;
    }
    private sealed record Mark((string, string) Place, string Of);
    private sealed record Visit(Guid Id, Guid OrderId, string Number, Guid ConsumerId, DateOnly On, VisitResult Result, string? Note);

    private async Task<List<Application>> ApplicationsAsync(CancellationToken token) =>
        (await db.ServiceApplications.AsNoTracking().Select(a => new
        {
            a.Id, a.ApplicationNumber, a.ApplicantName, a.ApplicationState, a.CreatedAt, a.CompletedAt, a.DecidedAt, a.ConsumerId, a.Route.ZoneId, Zone = a.Route.Zone.Name, Barangay = a.Route.Zone.Barangay.Name,
            a.ClassificationId, Classification = a.Classification.Name, Fees = a.Fees.Select(f => new { f.Description, f.Amount }).ToList(),
        }).ToListAsync(token)).Where(a => scope.Has(a.ZoneId, a.ClassificationId)).Select(a => new Application(a.Id, a.ApplicationNumber, a.ApplicantName, a.ApplicationState, LocalClock.DateOf(a.CreatedAt),
            a.ApplicationState == ApplicationStatus.Completed && a.CompletedAt is { } done ? LocalClock.DateOf(done) : null, a.ApplicationState == ApplicationStatus.Rejected && a.DecidedAt is { } no ? LocalClock.DateOf(no) : null,
            a.ConsumerId, (a.ZoneId.ToString(), $"{a.Zone}, {a.Barangay}"), (a.ClassificationId.ToString(), a.Classification), a.Fees.Sum(f => f.Amount), a.Fees.Select(f => (f.Description, f.Amount)).ToList())).ToList();

    private async Task<List<Order>> OrdersAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.DisconnectionOrders.AsNoTracking().Where(o => (o.DisconnectedOn >= from && o.DisconnectedOn <= to) || (o.ReconnectedOn >= from && o.ReconnectedOn <= to))
            // An order made for someone cut before Water Works was not cut here.
            .Select(o => new Order(o.Id, o.OrderNumber, o.ConsumerId, o.ReasonKind, o.OrderState, o.ReasonKind == DisconnectionReason.AlreadyDisconnected ? null : o.DisconnectedOn, o.ReconnectedOn, o.AmountDue)).ToListAsync(token))
        .Where(o => scope.Has(o.ConsumerId)).ToList();

    private async Task<List<Visit>> VisitsAsync(AnalyticsPeriod period, CancellationToken token) =>
        (await db.DisconnectionVisits.AsNoTracking().Where(v => v.VisitedOn >= period.From && v.VisitedOn <= period.To).Select(v => new Visit(v.Id, v.OrderId, v.Order.OrderNumber, v.Order.ConsumerId, v.VisitedOn, v.Result, v.Note)).ToListAsync(token))
        .Where(v => scope.Has(v.ConsumerId)).ToList();

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var applications = await ApplicationsAsync(token);
        var orders = await OrdersAsync(before.From, period.To, token);
        AnalyticsKpi Of(string key, string label, Func<AnalyticsPeriod, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Count) => new(key, label, of(period), of(before), unit);
        AnalyticsKpi[] kpis =
        [
            new("active", "Active consumers", scope.People.Count(p => p.State == ConsumerStatus.Active), null, AnalyticsUnit.Count, true),
            Of("applied", "Applications received", r => applications.Count(a => r.Covers(a.AppliedOn))),
            Of("connected", "New connections", r => applications.Count(a => r.Covers(a.ConnectedOn))),
            Of("days", "Average days to connect", r => Average(applications.Where(a => r.Covers(a.ConnectedOn)).Select(a => a.Days!.Value)), AnalyticsUnit.Days),
            Of("cut", "Disconnected", r => orders.Count(o => r.Covers(o.CutOn))),
            Of("back", "Reconnected", r => orders.Count(o => r.Covers(o.BackOn))),
            Of("off", "Average days without water", r => Average(orders.Where(o => r.Covers(o.BackOn) && o.Days is not null).Select(o => o.Days!.Value)), AnalyticsUnit.Days),
        ];
        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var connected = applications.Where(a => part.Covers(a.ConnectedOn)).ToList();
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), Values(("applied", applications.Count(a => part.Covers(a.AppliedOn))), ("connected", connected.Count), ("refused", applications.Count(a => part.Covers(a.TurnedDownOn))),
                ("days", Average(connected.Select(a => a.Days!.Value))), ("fees", connected.Sum(a => a.Fees)), ("cut", orders.Count(o => part.Covers(o.CutOn))), ("back", orders.Count(o => part.Covers(o.BackOn)))));
        }).ToList();

        var (nowConnected, cut, back) = (applications.Where(a => period.Covers(a.ConnectedOn)).ToList(), orders.Where(o => period.Covers(o.CutOn)).ToList(), orders.Where(o => period.Covers(o.BackOn)).ToList());
        AnalyticsBreakdown Places(string key, string title, Func<Person, (string, string)> person, Func<Application, (string, string)> application) =>
            By(key, title, [Number("active", "Active, today"), Number("off", "Disconnected, today"), Number("connected", "New connections"), Number("cut", "Disconnected"), Number("back", "Reconnected")],
                scope.People.Select(p => new Mark(person(p), p.State == ConsumerStatus.Active ? "active" : p.State == ConsumerStatus.Disconnected ? "off" : "")).Concat(nowConnected.Select(a => new Mark(application(a), "connected")))
                    .Concat(cut.Select(o => new Mark(person(scope.Of(o.ConsumerId)), "cut"))).Concat(back.Select(o => new Mark(person(scope.Of(o.ConsumerId)), "back"))), x => x.Place,
                x => new[] { "active", "off", "connected", "cut", "back" }.Select(k => (k, (decimal?)x.Count(i => i.Of == k))).ToArray());
        return new AnalyticsResult(period.From, period.To, kpis, [Number("applied", "Applications"), Number("connected", "New connections"), Number("refused", "Turned down"), Days("days", "Days from application to connection"),
            Money("fees", "Connection fees"), Number("cut", "Disconnected"), Number("back", "Reconnected")], points,
        [
            By("state", "Consumers by status, today", [Number("consumers", "Consumers")], scope.People, p => (p.State.ToString(), Words(p.State)), p => [("consumers", p.Count)]),
            Listing("stage", "Applications in progress, today", [Number("applications", "Applications")], Waiting.Select(s => (s.ToString(), Words(s))).ToList(), applications, a => a.State.ToString(), a => [("applications", a.Count)]),
            Places("zone", "By zone", p => p.ByZone, a => a.ByZone),
            Places("classification", "By classification", p => p.ByClassification, a => a.ByClassification),
            By("reason", "Why service was cut", [Number("orders", "Disconnected"), Money("owed", "Owed when ordered")], cut, o => (o.Reason.ToString(), Words(o.Reason)), o => [("orders", o.Count), ("owed", o.Sum(x => x.AmountDue))]),
            By("visit", "Visits that did not end in a cut", [Number("visits", "Visits")], await VisitsAsync(period, token), v => (v.Result.ToString(), Words(v.Result)), v => [("visits", v.Count)]),
            By("fee", "Fees of new connections", [Money("amount", "Amount"), Number("times", "Times charged")], nowConnected.SelectMany(a => a.FeeLines), f => (f.Name, f.Name), f => [("amount", f.Sum(x => x.Amount)), ("times", f.Count)]),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        switch (drill.Figure)
        {
            case "active" or "state":
                var state = drill.Figure == "active" ? nameof(ConsumerStatus.Active) : drill.Key;
                return People(p => p.State.ToString() == state);
            // The row's first column: who is active there now.
            case "zone" or "classification":
                return People(p => p.State == ConsumerStatus.Active && p.KeyIn(drill.Figure) == drill.Key);
            case "visit":
                return AnalyticsRecords.Of((await VisitsAsync(part, token)).Where(v => v.Result.ToString() == drill.Key).Select(v => scope.Record("disconnection", v.Id, v.ConsumerId, v.Number, v.On, Words(v.Result), null, v.Note)));
            case "cut": return await Orders(o => part.Covers(o.CutOn), o => o.CutOn);
            case "back" or "off": return await Orders(o => part.Covers(o.BackOn) && (drill.Figure == "back" || o.Days is not null), o => o.BackOn);
            case "reason": return await Orders(o => part.Covers(o.CutOn) && o.Reason.ToString() == drill.Key, o => o.CutOn);
            case "applied": return await Applications(a => part.Covers(a.AppliedOn), a => a.AppliedOn, _ => null);
            case "connected" or "days": return await Applications(a => part.Covers(a.ConnectedOn), a => a.ConnectedOn, _ => null);
            case "refused": return await Applications(a => part.Covers(a.TurnedDownOn), a => a.TurnedDownOn, _ => null);
            case "fees": return await Applications(a => part.Covers(a.ConnectedOn) && a.Fees != 0, a => a.ConnectedOn, a => a.Fees);
            case "fee": return await Applications(a => part.Covers(a.ConnectedOn) && a.FeeLines.Any(f => f.Name == drill.Key), a => a.ConnectedOn, a => a.FeeLines.Where(f => f.Name == drill.Key).Sum(f => f.Amount));
            case "stage": return await Applications(a => Waiting.Contains(a.State) && a.State.ToString() == drill.Key, a => a.AppliedOn, _ => null);
            default: throw NoSuchFigure();
        }

        AnalyticsRecords People(Func<Person, bool> of) => AnalyticsRecords.Of(scope.People.Where(of).Select(p => scope.Record("consumer", p.Id, p.Id, p.AccountNo, null, p.State.ToString(), null)));
        async Task<AnalyticsRecords> Orders(Func<Order, bool> of, Func<Order, DateOnly?> on) => AnalyticsRecords.Of((await OrdersAsync(part.From, part.To, token)).Where(of)
            .Select(o => scope.Record("disconnection", o.Id, o.ConsumerId, o.Number, on(o), Words(o.State), null, o.Days is { } days && drill.Figure is "back" or "off" ? $"{o.Days:0} days without water" : Words(o.Reason))));
        async Task<AnalyticsRecords> Applications(Func<Application, bool> of, Func<Application, DateOnly?> on, Func<Application, decimal?> amount) => AnalyticsRecords.Of((await ApplicationsAsync(token)).Where(of)
            .Select(a => new AnalyticsRecord("application", a.Id, a.ConsumerId, a.Number, on(a), a.Name, Words(a.State), amount(a), a.ByZone.Item2)));
    }
}
