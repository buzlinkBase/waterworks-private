using System.Globalization;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

/// <summary>How a location does its repairs. Each choice is a setting.</summary>
/// <param name="ApprovalFrom">A job whose estimate is at least this needs approval. 0: every job. Null: none.</param>
/// <param name="EmergencyFirst">An emergency may start before its cost is approved. Reports name the ones that did.</param>
/// <param name="SeparateVerifier">The work is checked by someone other than who recorded it as done.</param>
/// <param name="ChecklistRequired">Everything is ticked before the work can be recorded as done.</param>
/// <param name="HoldPauses">Time on hold doesn't count against the repair target.</param>
/// <param name="SoonHours">A job is marked nearly late this many hours before its target.</param>
/// <param name="NearbyMeters">How close another report must be to be shown as maybe the same problem.</param>
/// <param name="RepeatDays">A repair of the same kind at the same place within this many days counts as a repeat.</param>
/// <param name="Causes">What the crew chooses from when it says why it happened.</param>
/// <param name="WaterCost">What it costs to produce 1 m³, to value the water a leak lost. Null: lost water is shown in m³ only.</param>
public sealed record MaintenanceRulesDto(
    decimal? ApprovalFrom, bool EmergencyFirst, bool SeparateVerifier, bool ChecklistRequired, bool HoldPauses, int SoonHours, int NearbyMeters, int RepeatDays, IReadOnlyList<string> Causes, decimal? WaterCost = null);

public static class MaintenanceRules
{
    /// <summary>The usual practice. A location that never opened the settings works by these.</summary>
    public static readonly MaintenanceRulesDto Default = new(5000m, true, true, true, true, 4, 100, 90,
        ["Old or worn pipe", "High pressure", "Damaged by digging or a vehicle", "Poor workmanship", "Soil movement", "Worn part", "Blocked or dirty line", "Power failure", "Damaged by the consumer", "Tampering", "Not found"]);

    private const string Prefix = "maintenance.";
    private const int CausesLength = 500, CauseLength = 100;

    public static async Task<MaintenanceRulesDto> ReadAsync(WaterWorksContext db, CancellationToken token)
    {
        var v = await db.LocationSettings.AsNoTracking().Where(s => s.Key.StartsWith(Prefix)).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        bool Yes(string key, bool fallback) => v.TryGetValue(key, out var x) ? x == "true" : fallback;
        int Whole(string key, int fallback) => int.TryParse(v.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? x : fallback;
        // Saved but empty means never; not saved means the usual.
        decimal? from = !v.TryGetValue(SettingKeys.MaintenanceApprovalFrom, out var text) ? Default.ApprovalFrom
            : decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;
        return new MaintenanceRulesDto(from, Yes(SettingKeys.MaintenanceEmergencyFirst, Default.EmergencyFirst), Yes(SettingKeys.MaintenanceSeparateVerifier, Default.SeparateVerifier),
            Yes(SettingKeys.MaintenanceChecklistRequired, Default.ChecklistRequired), Yes(SettingKeys.MaintenanceHoldPauses, Default.HoldPauses),
            Whole(SettingKeys.MaintenanceSoonHours, Default.SoonHours), Whole(SettingKeys.MaintenanceNearbyMeters, Default.NearbyMeters), Whole(SettingKeys.MaintenanceRepeatDays, Default.RepeatDays),
            v.TryGetValue(SettingKeys.MaintenanceCauses, out var causes) ? Lines(causes) : Default.Causes,
            decimal.TryParse(v.GetValueOrDefault(SettingKeys.MaintenanceWaterCost), NumberStyles.Number, CultureInfo.InvariantCulture, out var water) ? water : null);
    }

    /// <summary>Checks the rules and writes them. The caller saves.</summary>
    public static async Task WriteAsync(WaterWorksContext db, MaintenanceRulesDto r, CancellationToken token)
    {
        if (r.ApprovalFrom is { } from && (from < 0 || decimal.Round(from, 2) != from)) throw new RuleException("The estimate that needs approval must be 0 or more, with at most two decimals.");
        if (r.SoonHours is < 0 or > 720) throw new RuleException("The hours before a target must be from 0 to 720.");
        if (r.NearbyMeters is < 0 or > 5000) throw new RuleException("The distance must be from 0 to 5,000 meters.");
        if (r.RepeatDays is < 1 or > 730) throw new RuleException("The days for a repeat repair must be from 1 to 730.");
        if (r.WaterCost is { } water && (water < 0 || water > 1_000_000m || decimal.Round(water, 2) != water)) throw new RuleException("The cost of 1 m³ must be 0 or more, with at most two decimals.");
        var causes = Lines(string.Join('\n', r.Causes ?? []));
        if (causes.Count == 0) throw new RuleException("List at least one cause.");
        if (causes.Any(c => c.Length > CauseLength)) throw new RuleException($"A cause can be at most {CauseLength} characters.");
        var joined = string.Join('\n', causes);
        if (joined.Length > CausesLength) throw new RuleException($"The causes can be at most {CausesLength} characters in all.");

        static string Flag(bool value) => value ? "true" : "false";
        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        (string Key, string Value, string Description)[] rows =
        [
            (SettingKeys.MaintenanceApprovalFrom, r.ApprovalFrom?.ToString(CultureInfo.InvariantCulture) ?? "", "A job order whose estimate is at least this needs approval. 0 = every job. Empty = none."),
            (SettingKeys.MaintenanceEmergencyFirst, Flag(r.EmergencyFirst), "An emergency job may start before its cost is approved."),
            (SettingKeys.MaintenanceSeparateVerifier, Flag(r.SeparateVerifier), "Finished work is checked by someone other than who recorded it."),
            (SettingKeys.MaintenanceChecklistRequired, Flag(r.ChecklistRequired), "The whole checklist is ticked before work is recorded as done."),
            (SettingKeys.MaintenanceHoldPauses, Flag(r.HoldPauses), "Time on hold doesn't count against the repair target."),
            (SettingKeys.MaintenanceSoonHours, Number(r.SoonHours), "Hours before its target that a job is marked nearly late."),
            (SettingKeys.MaintenanceNearbyMeters, Number(r.NearbyMeters), "How close another report must be, in meters, to be shown as maybe the same problem."),
            (SettingKeys.MaintenanceRepeatDays, Number(r.RepeatDays), "A repair of the same kind at the same place within this many days is a repeat."),
            (SettingKeys.MaintenanceCauses, joined, "The causes a crew chooses from, one a line."),
            (SettingKeys.MaintenanceWaterCost, r.WaterCost?.ToString(CultureInfo.InvariantCulture) ?? "", "What it costs to produce 1 m³, to value the water a leak lost. Empty = not valued."),
        ];
        var have = await db.LocationSettings.Where(s => s.Key.StartsWith(Prefix)).ToDictionaryAsync(s => s.Key, token);
        foreach (var (key, value, description) in rows)
            if (have.TryGetValue(key, out var setting)) setting.Value = value;
            else db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
    }

    internal static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>A checklist as it is stored: one line each, none longer than a task can be.</summary>
    internal static string? Checklist(IReadOnlyList<string>? lines)
    {
        var list = Lines(string.Join('\n', lines ?? []));
        if (list.Count > 40) throw new RuleException("A checklist can have at most 40 lines.");
        if (list.Any(l => l.Length > 200)) throw new RuleException("A line of the checklist can be at most 200 characters.");
        return Text.Optional(string.Join('\n', list), "The checklist", 2000);
    }
}

public enum Timeliness { None, OnTime, Soon, Late }

/// <summary>Whether a job met, or can still meet, its targets. One place, so the lists, the dashboard and the reports agree.</summary>
public static class JobTargets
{
    public static readonly JobOrderStatus[] Open = [JobOrderStatus.ForApproval, JobOrderStatus.Ready, JobOrderStatus.Assigned, JobOrderStatus.InProgress, JobOrderStatus.OnHold, JobOrderStatus.Done];
    public static readonly JobOrderStatus[] Planning = [JobOrderStatus.ForApproval, JobOrderStatus.Ready, JobOrderStatus.Assigned];
    public static readonly JobOrderStatus[] Working = [JobOrderStatus.InProgress, JobOrderStatus.OnHold];

    public static bool IsOpen(JobOrderStatus state) => Open.Contains(state);

    /// <summary>The repair target as it stands now: a hold that pauses it is still pushing it back.</summary>
    public static DateTime? RepairDue(JobOrder j, DateTime now) =>
        j.RepairDueAt is { } due && j is { JobState: JobOrderStatus.OnHold, HoldPauses: true, HoldStartedAt: { } since } && now > since ? due + (now - since) : j.RepairDueAt;

    public static Timeliness Response(JobOrder j, DateTime now, int soonHours) => Of(j.ResponseDueAt, j.StartedAt, j.JobState, now, soonHours);
    public static Timeliness Repair(JobOrder j, DateTime now, int soonHours) => Of(RepairDue(j, now), j.DoneAt, j.JobState, now, soonHours);

    private static Timeliness Of(DateTime? due, DateTime? met, JobOrderStatus state, DateTime now, int soonHours)
    {
        if (due is not { } limit) return Timeliness.None;
        if (met is { } at) return at > limit ? Timeliness.Late : Timeliness.OnTime;
        // Dropped before it was done: there is nothing to be late with.
        if (state is JobOrderStatus.Rejected or JobOrderStatus.Cancelled) return Timeliness.None;
        return now > limit ? Timeliness.Late : now > limit.AddHours(-soonHours) ? Timeliness.Soon : Timeliness.OnTime;
    }

    /// <summary>Open and past a target it hasn't met.</summary>
    public static IQueryable<JobOrder> Late(this IQueryable<JobOrder> q, DateTime now) => q.Where(j => Open.Contains(j.JobState) && (
        (j.StartedAt == null && j.ResponseDueAt < now)
        || (j.DoneAt == null && (j.JobState == JobOrderStatus.OnHold && j.HoldPauses ? j.RepairDueAt < j.HoldStartedAt : j.RepairDueAt < now))));

    /// <summary>Hours actually spent on it from start to finish, holds left out.</summary>
    public static decimal? WorkHours(JobOrder j) => j is { StartedAt: { } s, DoneAt: { } d } ? Math.Round(Math.Max(0m, (decimal)(d - s).TotalHours - j.HoldMinutes / 60m), 2) : null;

    /// <summary>What the water it lost cost to produce, at the cost of its day. Null without an estimate, or while no cost is set.</summary>
    public static decimal? WaterCost(JobOrder j, decimal? today) => j.WaterLost is { } lost && (j.WaterUnitCost ?? today) is { } each ? JobOrderService.LineCost(each, lost) : null;

    /// <summary>Hours from the report to the finished work, holds included: how long the consumer waited.</summary>
    public static decimal? RepairHours(JobOrder j) => j.DoneAt is { } d ? Math.Round((decimal)(d - j.ReportedAt).TotalHours, 2) : null;
}

/// <summary>Times leave the API marked as UTC, so each browser shows its own.</summary>
internal static class Times
{
    public static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    public static DateTime? Utc(DateTime? value) => value is { } v ? Utc(v) : null;
}

/// <summary>Where a problem is: what was given, filled in from the consumer or the asset.</summary>
internal sealed record Place(Guid? ConsumerId, Guid? AssetId, Guid? ZoneId, string? Address, decimal? Latitude, decimal? Longitude, string? ContactName, string? ContactNo)
{
    public static async Task<Place> ResolveAsync(WaterWorksContext db, Guid? consumerId, Guid? assetId, Guid? zoneId, string? address, decimal? latitude, decimal? longitude, CancellationToken token)
    {
        if (latitude is < -90 or > 90) throw new RuleException("Latitude must be between -90 and 90.");
        if (longitude is < -180 or > 180) throw new RuleException("Longitude must be between -180 and 180.");
        if (latitude is null != longitude is null) throw new RuleException("Enter both the latitude and the longitude, or neither.");
        var where = Text.Optional(address, "The address", 300);

        var consumer = consumerId is { } c ? await db.Consumers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c, token) ?? throw new NotFoundException("The consumer") : null;
        var asset = assetId is { } a ? await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == a, token) ?? throw new NotFoundException("The asset") : null;
        if (zoneId is { } z && !await db.Zones.AnyAsync(x => x.Id == z, token)) throw new RuleException("Choose a zone of this location.");
        if (consumer is null && asset is null && where is null && latitude is null) throw new RuleException("Say where it is: a consumer, an asset, an address or a place on the map.");

        var pinned = latitude is not null;
        return new Place(consumerId, assetId, zoneId ?? asset?.ZoneId ?? consumer?.ZoneId, where ?? asset?.Address ?? consumer?.Address,
            pinned ? latitude : asset?.Latitude ?? consumer?.Latitude, pinned ? longitude : asset?.Longitude ?? consumer?.Longitude, consumer?.Name, consumer?.ContactNo);
    }

    public static double Meters(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        static double Rad(decimal d) => (double)d * Math.PI / 180;
        var (dLat, dLon) = (Rad(lat2 - lat1), Rad(lon2 - lon1));
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * 6_371_000 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
