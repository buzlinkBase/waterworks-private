using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Aging;

/// <param name="Amounts">What is unpaid in each bucket, in the order of <see cref="AgingReport.Buckets"/>.</param>
public sealed record AgingRow(Guid ConsumerId, string AccountNo, string Name, string Route, IReadOnlyList<decimal> Amounts, decimal Total);
public sealed record AgingReport(DateOnly AsOf, IReadOnlyList<string> Buckets, IReadOnlyList<decimal> Totals, decimal Total, IReadOnlyList<AgingRow> Rows);
public sealed record AgingBucketsDto(string Boundaries);

public interface IAgingService
{
    Task<AgingBucketsDto> GetBucketsAsync(CancellationToken token);
    Task<AgingBucketsDto> SaveBucketsAsync(AgingBucketsDto request, CancellationToken token);
    Task<AgingReport> GetAsync(DateOnly? asOf, CancellationToken token);
}

/// <summary>
/// Who owes, split by how long the charge has been open. Charges are aged from the ledger date with the same
/// oldest-first payment rule the cashier uses. The bucket boundaries are a setting (days, default 30, 60, 90).
/// </summary>
public sealed class AgingService(IUnitOfWorkService uow, TimeProvider clock) : IAgingService
{
    private readonly WaterWorksContext db = uow.Context;

    public const string Default = "30,60,90";

    public async Task<AgingBucketsDto> GetBucketsAsync(CancellationToken token)
    {
        var value = await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.AgingBuckets).Select(s => s.Value).FirstOrDefaultAsync(token);
        return new AgingBucketsDto(string.IsNullOrWhiteSpace(value) ? Default : value);
    }

    public async Task<AgingBucketsDto> SaveBucketsAsync(AgingBucketsDto request, CancellationToken token)
    {
        var parsed = Parse(request.Boundaries);
        var text = string.Join(",", parsed);
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == SettingKeys.AgingBuckets, token);
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = SettingKeys.AgingBuckets, Value = text, Description = "Days that split the aging report into buckets, comma separated." });
        else setting.Value = text;
        await uow.CommitChangesAsync("", token);
        return new AgingBucketsDto(text);
    }

    internal static List<int> Parse(string? text)
    {
        var parts = (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var numbers = new List<int>();
        foreach (var p in parts)
        {
            if (!int.TryParse(p, out var n) || n < 1 || n > 3650) throw new RuleException($"\"{p}\" is not a number of days between 1 and 3650.");
            numbers.Add(n);
        }
        if (numbers.Count is 0 or > 6) throw new RuleException("Give between one and six boundaries, for example 30, 60, 90.");
        var sorted = numbers.Distinct().Order().ToList();
        return sorted;
    }

    public async Task<AgingReport> GetAsync(DateOnly? asOf, CancellationToken token)
    {
        var date = asOf ?? LocalClock.Today(clock);
        var bounds = Parse((await GetBucketsAsync(token)).Boundaries);
        var labels = new List<string> { $"0–{bounds[0]} days" };
        for (var i = 1; i < bounds.Count; i++) labels.Add($"{bounds[i - 1] + 1}–{bounds[i]} days");
        labels.Add($"Over {bounds[^1]} days");

        var rows = await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate <= date)
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var people = await db.Consumers.AsNoTracking().Select(c => new { c.Id, c.AccountNo, c.Name, Route = c.Route.Name }).ToDictionaryAsync(c => c.Id, token);

        var result = new List<AgingRow>();
        foreach (var group in rows.GroupBy(r => r.ConsumerId))
        {
            var due = Receivables.Compute(group.Key, group.Select(r => r.Row).ToList());
            if (due.OpenItems.Count == 0 || !people.TryGetValue(group.Key, out var p)) continue;
            var amounts = new decimal[labels.Count];
            foreach (var item in due.OpenItems)
            {
                var age = date.DayNumber - item.Date.DayNumber;
                var index = bounds.FindIndex(b => age <= b);
                amounts[index < 0 ? bounds.Count : index] += item.Open;
            }
            var total = amounts.Sum();
            if (total > 0) result.Add(new AgingRow(group.Key, p.AccountNo, p.Name, p.Route, amounts, total));
        }
        result = result.OrderByDescending(r => r.Amounts[^1]).ThenByDescending(r => r.Total).ToList();
        var totals = Enumerable.Range(0, labels.Count).Select(i => result.Sum(r => r.Amounts[i])).ToList();
        return new AgingReport(date, labels, totals, totals.Sum(), result);
    }
}
