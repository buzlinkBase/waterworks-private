using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Reports;

public sealed record ReportRecipient(Guid UserId, string Name, string Email);
public sealed record ReportScheduleDto(Guid Id, string ReportKey, string ReportTitle, ReportFormat Format, ReportFrequency Frequency, DayOfWeek? DayOfWeek, int? DayOfMonth, int Hour,
    IReadOnlyList<Guid> RecipientIds, IReadOnlyList<string> RecipientNames, bool IsActive, string CreatedBy, DateTime? NextAt, DateTime? LastSentAt, string? LastError);
public sealed record ReportScheduleRequest(string? ReportKey, ReportFormat Format, ReportFrequency Frequency, DayOfWeek? DayOfWeek, int? DayOfMonth, int Hour, IReadOnlyList<Guid>? RecipientIds, bool IsActive = true);

/// <param name="File">Null when the file was too large to email.</param>
public sealed record ReportEmail(string To, string FromName, string Subject, string Html, string Text, ReportFile? File);

public interface IReportMailer
{
    /// <summary>Whether this server can send email.</summary>
    bool IsReady => true;
    Task SendAsync(IReadOnlyList<ReportEmail> emails, CancellationToken token);
}

public interface IReportScheduleService
{
    Task<IReadOnlyList<ReportScheduleDto>> GetAsync(CancellationToken token);
    /// <summary>Who a report may be sent to: the members who may take reports away.</summary>
    Task<IReadOnlyList<ReportRecipient>> GetRecipientsAsync(CancellationToken token);
    Task<ReportScheduleDto> SaveAsync(Guid? id, ReportScheduleRequest request, string? locationName, CancellationToken token);
    Task DeleteAsync(Guid id, CancellationToken token);
    /// <summary>Sends it now, about the latest days it would have covered. The schedule stays as it is. Returns how many people it went to.</summary>
    Task<int> SendNowAsync(Guid id, CancellationToken token);
    /// <summary>Sends this location's reports that are due.</summary>
    Task RunDueAsync(CancellationToken token);
}

/// <summary>
/// Reports that email themselves. They carry consumers' names and debts, so they only go to members of the location who may export
/// reports, and that is asked again each time: someone who left, or lost the permission, stops receiving them.
/// </summary>
public sealed class ReportScheduleService(IUnitOfWorkService uow, IReportService reports, IReportFiles files, IMemberDirectory members, IReportMailer mailer, ICurrentUser user, TimeProvider clock,
    ILogger<ReportScheduleService> logger) : IReportScheduleService
{
    public const string Permission = "waterworks:Water Reports:Export";
    /// <summary>A larger file is left out, and the email says so. The mail message takes at most this much.</summary>
    public const int MaxFileBytes = 5 * 1024 * 1024;
    private const int MaxRecipients = 20;
    /// <summary>Long enough to make and send one; after it, a report whose server stopped halfway is tried again.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(15);

    private readonly WaterWorksContext db = uow.Context;
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<ReportScheduleDto>> GetAsync(CancellationToken token)
    {
        var rows = await db.ReportSchedules.AsNoTracking().OrderBy(s => s.CreatedAt).ToListAsync(token);
        if (rows.Count == 0) return [];
        var names = (await members.GetAsync(token)).ToDictionary(m => m.UserId, m => m.Name);
        return rows.Select(s => Map(s, names)).ToList();
    }

    public async Task<IReadOnlyList<ReportRecipient>> GetRecipientsAsync(CancellationToken token) =>
        (await members.GetAsync(token)).Where(MayReceive).OrderBy(m => m.Name).Select(m => new ReportRecipient(m.UserId, m.Name, m.Email)).ToList();

    public async Task<ReportScheduleDto> SaveAsync(Guid? id, ReportScheduleRequest request, string? locationName, CancellationToken token)
    {
        var info = reports.Catalog.FirstOrDefault(r => r.Key == request.ReportKey) ?? throw new RuleException("Choose the report.");
        if (info.NeedsConsumer) throw new RuleException($"{info.Title} is about one consumer, so it can't be scheduled.");
        if (!Enum.IsDefined(request.Format) || !Enum.IsDefined(request.Frequency)) throw new RuleException("Choose the file and how often it is sent.");
        if (request.Hour is < 0 or > 23) throw new RuleException("Choose the hour it is sent.");
        if (request.Frequency == ReportFrequency.Weekly && (request.DayOfWeek is not { } weekday || !Enum.IsDefined(weekday))) throw new RuleException("Choose the day of the week.");
        if (request.Frequency == ReportFrequency.Monthly && request.DayOfMonth is not (>= 1 and <= 28)) throw new RuleException("Choose a day of the month from 1 to 28.");
        var recipients = (request.RecipientIds ?? []).Distinct().ToList();
        if (recipients.Count == 0) throw new RuleException("Choose who receives it.");
        if (recipients.Count > MaxRecipients) throw new RuleException($"At most {MaxRecipients} people can receive it.");
        var allowed = (await members.GetAsync(token)).Where(MayReceive).Select(m => m.UserId).ToHashSet();
        if (allowed.Count == 0) throw new RuleException("The members of this location could not be read. Try again in a moment.");
        if (!recipients.All(allowed.Contains)) throw new RuleException("A report can only be sent to members who may export reports.");

        var row = id is null ? new ReportSchedule { Id = Guid.CreateVersion7(), CreatedBy = user.Name ?? "Unknown" } : await OneAsync(id.Value, token);
        (row.ReportKey, row.Format, row.Frequency, row.Hour, row.IsActive) = (info.Key, request.Format, request.Frequency, request.Hour, request.IsActive);
        row.DayOfWeek = request.Frequency == ReportFrequency.Weekly ? request.DayOfWeek : null;
        row.DayOfMonth = request.Frequency == ReportFrequency.Monthly ? request.DayOfMonth : null;
        row.Recipients = string.Join(',', recipients);
        row.LocationName = Text.Clean(locationName) is { } name ? name[..Math.Min(name.Length, 200)] : "Water Works";
        (row.DueAt, row.TryAfter, row.LastError) = (NextAfterNow(row), null, null);
        row.Version++;
        if (id is null) db.ReportSchedules.Add(row);
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("This report is being sent right now. Try again in a moment."); }
        return (await GetAsync(token)).Single(s => s.Id == row.Id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken token)
    {
        db.ReportSchedules.Remove(await OneAsync(id, token));
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("This report is being sent right now. Try again in a moment."); }
    }

    public async Task<int> SendNowAsync(Guid id, CancellationToken token)
    {
        var row = await db.ReportSchedules.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, token) ?? throw new NotFoundException("The scheduled report");
        return await SendAsync(row, ReportTimes.Latest(row, LocalClock.Now(clock)), token);
    }

    public async Task RunDueAsync(CancellationToken token)
    {
        var now = UtcNow;
        var due = await db.ReportSchedules.AsNoTracking().Where(s => s.IsActive && s.DueAt <= now && (s.TryAfter == null || s.TryAfter <= now)).Select(s => s.Id).ToListAsync(token);
        foreach (var id in due)
        {
            db.ChangeTracker.Clear();
            try { await RunOneAsync(id, token); }
            catch (DbUpdateConcurrencyException) { /* Another server took it, or it was just edited. */ }
        }
    }

    private async Task RunOneAsync(Guid id, CancellationToken token)
    {
        var row = await db.ReportSchedules.FirstOrDefaultAsync(s => s.Id == id, token);
        if (row is null || !row.IsActive || row.DueAt > UtcNow || row.TryAfter > UtcNow) return;
        row.TryAfter = UtcNow + Retry;
        row.Version++;
        await uow.CommitChangesAsync("", token);

        // After a long stop only the latest is sent, not one for every day missed.
        var at = ReportTimes.Latest(row, LocalClock.Now(clock));
        try
        {
            await SendAsync(row, at, token);
            (row.LastSentAt, row.LastError) = (UtcNow, null);
        }
        catch (Exception ex) when (ex is RuleException or NotFoundException)
        {
            // Trying again would give the same answer: say why, and wait for the next time.
            row.LastError = Short(ex.Message);
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            logger.LogError(ex, "Scheduled report {ScheduleId} ({Report}) was not sent; it is tried again", row.Id, row.ReportKey);
            row.LastError = "It could not be sent. It is tried again every 15 minutes.";
            row.Version++;
            await uow.CommitChangesAsync("", token);
            return;
        }
        (row.DueAt, row.TryAfter) = (NextAfterNow(row), null);
        row.Version++;
        await uow.CommitChangesAsync("", token);
    }

    private async Task<int> SendAsync(ReportSchedule row, DateTime at, CancellationToken token)
    {
        var everyone = await members.GetAsync(token);
        if (everyone.Count == 0) throw new InvalidOperationException("The members of the location could not be read.");
        var ids = IdsOf(row).ToHashSet();
        var to = everyone.Where(m => ids.Contains(m.UserId) && MayReceive(m)).ToList();
        if (to.Count == 0) throw new RuleException("Nobody on its list may receive reports any more.");

        var info = reports.Catalog.FirstOrDefault(r => r.Key == row.ReportKey) ?? throw new RuleException("This report no longer exists.");
        var (from, until) = ReportTimes.Covers(row.Frequency, DateOnly.FromDateTime(at));
        var query = new ReportQuery(info.NeedsPeriod ? await PeriodAsync(until, token) : null, info.NeedsDates ? from : null, info.NeedsDates ? until : null);
        var file = await files.CreateAsync(row.ReportKey, row.Format, query, row.LocationName, token);

        var fits = file.Content.Length <= MaxFileBytes;
        var said = fits ? "The report is attached." : "The report is too large to email. Open it in Water Works, under Reports.";
        string E(string text) => WebUtility.HtmlEncode(text);
        var html = $"<p><strong>{E(file.Report.Title)}</strong><br>{E(row.LocationName)}<br>{E(file.Report.Subtitle)}</p><p>{said}</p>"
            + $"<p style=\"color:#666\">You receive this because {E(row.CreatedBy)} scheduled it in Water Works. It can be changed there under Scheduled reports.</p>";
        var text = $"{file.Report.Title}\n{row.LocationName}\n{file.Report.Subtitle}\n\n{said}\n\nYou receive this because {row.CreatedBy} scheduled it in Water Works. It can be changed there under Scheduled reports.";
        var subject = $"{file.Report.Title} · {row.LocationName}";
        await mailer.SendAsync(to.Select(m => new ReportEmail(m.Email, row.LocationName, subject.Length > 200 ? subject[..200] : subject, html, text, fits ? file : null)).ToList(), token);
        return to.Count;
    }

    /// <summary>The billing month the last day covered belongs to, or the latest one before it.</summary>
    private async Task<Guid> PeriodAsync(DateOnly day, CancellationToken token) =>
        await db.BillingPeriods.AsNoTracking().Where(p => p.Year < day.Year || (p.Year == day.Year && p.Month <= day.Month)).OrderByDescending(p => p.Year).ThenByDescending(p => p.Month)
            .Select(p => (Guid?)p.Id).FirstOrDefaultAsync(token) ?? throw new RuleException("There is no billing period for it yet.");

    private async Task<ReportSchedule> OneAsync(Guid id, CancellationToken token) => await db.ReportSchedules.FirstOrDefaultAsync(s => s.Id == id, token) ?? throw new NotFoundException("The scheduled report");

    private static bool MayReceive(Member m) => m.Can(Permission) && !string.IsNullOrWhiteSpace(m.Email);
    private static IReadOnlyList<Guid> IdsOf(ReportSchedule s) => s.Recipients.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
    private static string Short(string text) => text.Length > 500 ? text[..500] : text;
    private DateTime NextAfterNow(ReportSchedule s) => LocalClock.ToUtc(ReportTimes.Next(s, LocalClock.Now(clock)));

    private ReportScheduleDto Map(ReportSchedule s, Dictionary<Guid, string> names)
    {
        var ids = IdsOf(s);
        return new ReportScheduleDto(s.Id, s.ReportKey, reports.Catalog.FirstOrDefault(r => r.Key == s.ReportKey)?.Title ?? s.ReportKey, s.Format, s.Frequency, s.DayOfWeek, s.DayOfMonth, s.Hour,
            ids, ids.Where(names.ContainsKey).Select(i => names[i]).ToList(), s.IsActive, s.CreatedBy, s.IsActive ? Utc(s.DueAt) : null, s.LastSentAt is { } sent ? Utc(sent) : null, s.LastError);
    }

    // The database gives times back without saying they are UTC; the browser needs to know.
    private static DateTime Utc(DateTime time) => DateTime.SpecifyKind(time, DateTimeKind.Utc);
}
