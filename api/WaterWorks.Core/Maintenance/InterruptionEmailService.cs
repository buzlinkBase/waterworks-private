using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

/// <param name="CanSend">Whether this server can send email at all.</param>
/// <param name="Consumers">The active consumers of the zones.</param>
/// <param name="Reached">Those an email would reach.</param>
/// <param name="OptedOut">Those with an email who are set to get none about interruptions.</param>
/// <param name="Addresses">How many emails that is: accounts sharing an address get one.</param>
public sealed record InterruptionReach(bool CanSend, int Consumers, int Reached, int OptedOut, int Addresses);

public interface IInterruptionEmailService
{
    Task<InterruptionReach> ReachAsync(IReadOnlyList<Guid> zoneIds, CancellationToken token);

    /// <summary>Sends what this location's consumers haven't been told yet. Returns how many emails were handed over.</summary>
    /// <param name="pace">The wait after each, so a large zone doesn't go over the mail provider's limit.</param>
    Task<int> SendDueAsync(TimeSpan pace, CancellationToken token);
}

/// <summary>
/// Emails the consumers about water interruptions. Saving one only raises its round; this works out who still has to hear of it each
/// time it runs. So an opt-out, a changed address or a cancellation counts at once, and after a failure it goes on where it stopped.
/// </summary>
public sealed class InterruptionEmailService(IUnitOfWorkService uow, IReportMailer mailer, TimeProvider clock) : IInterruptionEmailService
{
    /// <summary>Longer than the mailer may take; after it, an email whose server stopped halfway is tried again.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(2);

    private readonly WaterWorksContext db = uow.Context;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<InterruptionReach> ReachAsync(IReadOnlyList<Guid> zoneIds, CancellationToken token)
    {
        var rows = await db.Consumers.AsNoTracking().Where(c => zoneIds.Contains(c.ZoneId) && c.ConsumerState == ConsumerStatus.Active)
            .Select(c => new { c.Email, c.NoInterruptionEmails }).ToListAsync(token);
        var reachable = rows.Where(c => Text.IsEmail(c.Email)).ToList();
        var willing = reachable.Where(c => !c.NoInterruptionEmails).ToList();
        return new InterruptionReach(mailer.IsReady, rows.Count, willing.Count, reachable.Count - willing.Count, willing.Select(c => Address(c.Email!)).Distinct().Count());
    }

    public async Task<int> SendDueAsync(TimeSpan pace, CancellationToken token)
    {
        var due = await db.WaterInterruptions.AsNoTracking().Where(i => i.EmailConsumers && i.EmailRound > i.EmailedRound).OrderBy(i => i.StartsAt).Select(i => i.Id).ToListAsync(token);
        var sent = 0;
        foreach (var id in due) sent += await SendAsync(id, pace, token);
        return sent;
    }

    private async Task<int> SendAsync(Guid id, TimeSpan pace, CancellationToken token)
    {
        db.ChangeTracker.Clear();
        var row = await db.WaterInterruptions.AsNoTracking().Include(i => i.Zones).ThenInclude(z => z.Zone).ThenInclude(z => z.Barangay).FirstOrDefaultAsync(i => i.Id == id, token);
        if (row is null) return 0;
        var (round, sent, left) = (row.EmailRound, 0, false);

        if (!IsPast(row, Now))
        {
            var known = await db.InterruptionEmails.AsNoTracking().Where(e => e.InterruptionId == id).ToDictionaryAsync(e => e.Email, token);
            foreach (var address in await AudienceAsync(row, known, token))
            {
                var before = known.GetValueOrDefault(address);
                if (before?.Round >= round) continue;
                // Changed or cancelled while this was sending: the next run tells the rest what is true now.
                if (!await db.WaterInterruptions.AnyAsync(i => i.Id == id && i.EmailRound == round && i.EmailConsumers, token)) return sent;
                if (before?.TryAfter > Now || await ClaimAsync(id, address, before is not null, token) is not { } claim) { left = true; continue; }

                await mailer.SendAsync([Compose(row, address, isFollowUp: claim.ToldAt is not null)], token);
                (claim.Round, claim.ToldAt, claim.TryAfter) = (round, claim.ToldAt ?? Now, null);
                claim.Version++;
                await uow.CommitChangesAsync("", token);
                sent++;
                if (pace > TimeSpan.Zero) await Task.Delay(pace, token);
            }
        }
        if (left) return sent;

        db.ChangeTracker.Clear();
        var done = await db.WaterInterruptions.FirstAsync(i => i.Id == id, token);
        done.EmailedRound = Math.Max(done.EmailedRound, round);
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { /* It was just changed, so there is a new round to send anyway. */ }
        return sent;
    }

    /// <summary>Takes the address for this server. Null when another one has it.</summary>
    private async Task<InterruptionEmail?> ClaimAsync(Guid id, string address, bool exists, CancellationToken token)
    {
        db.ChangeTracker.Clear();
        InterruptionEmail row;
        if (exists) row = await db.InterruptionEmails.FirstAsync(e => e.InterruptionId == id && e.Email == address, token);
        else db.InterruptionEmails.Add(row = new InterruptionEmail { Id = Guid.CreateVersion7(), InterruptionId = id, Email = address });
        if (row.TryAfter > Now) return null;
        row.TryAfter = Now + Retry;
        row.Version++;
        try { await uow.CommitChangesAsync("", token); return row; }
        catch (DbUpdateConcurrencyException) { return null; }
        catch (DbUpdateException) when (!exists) { db.ChangeTracker.Clear(); return null; } // added by another server at the same moment
    }

    /// <summary>The willing consumers of its zones and whoever was told before. Once it is over, only the latter.</summary>
    private async Task<IReadOnlyList<string>> AudienceAsync(WaterInterruption row, Dictionary<string, InterruptionEmail> known, CancellationToken token)
    {
        var open = row.InterruptionState is InterruptionStatus.Scheduled or InterruptionStatus.Ongoing;
        var zones = row.Zones.Select(z => z.ZoneId).ToList();
        var willing = await db.Consumers.AsNoTracking().Where(c => c.Email != null && !c.NoInterruptionEmails && c.ConsumerState != ConsumerStatus.Closed)
            .Select(c => new { c.Email, c.ZoneId, c.ConsumerState }).ToListAsync(token);
        return willing.Where(c => Text.IsEmail(c.Email)).Select(c => (Address: Address(c.Email!), Here: open && c.ConsumerState == ConsumerStatus.Active && zones.Contains(c.ZoneId)))
            .Where(c => c.Here || known.GetValueOrDefault(c.Address)?.ToldAt is not null).Select(c => c.Address).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>Too late to be of use, as after a long stop.</summary>
    private static bool IsPast(WaterInterruption i, DateTime now) => i.InterruptionState == InterruptionStatus.Restored ? i.RestoredAt < now.AddDays(-1) : i.ExpectedEndAt <= now;

    private static string Address(string email) => email.Trim().ToLowerInvariant();

    internal static ReportEmail Compose(WaterInterruption i, string to, bool isFollowUp)
    {
        static string At(DateTime utc) => LocalClock.ToLocal(utc).ToString("ddd, MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture);
        var place = i.LocationName ?? "Water Works";
        var (title, lead) = i.InterruptionState switch
        {
            InterruptionStatus.Restored => ("The water is back", "The water is on again. Let the tap run until it is clear."),
            InterruptionStatus.Cancelled => ("Water interruption cancelled", "The water interruption below will not go ahead."),
            _ when isFollowUp => ("Water interruption changed", "The details of the water interruption have changed. If your zone is not listed below, you are no longer affected."),
            _ when i.Kind == InterruptionKind.Emergency => ("Emergency water interruption", "The water in your area is off, or will be, because of an emergency."),
            _ => ("Water interruption notice", "The water in your area will be off for a while."),
        };
        var open = i.InterruptionState is InterruptionStatus.Scheduled or InterruptionStatus.Ongoing;
        var rows = new List<(string Label, string? Value)>
        {
            ("Why", i.Reason),
            ("Where", string.Join("; ", i.Zones.Select(z => $"{z.Zone.Name}, {z.Zone.Barangay.Name}").Order(StringComparer.Ordinal))),
            ("Streets or areas", i.Areas),
            ("Water off", At(i.StartsAt)),
            i.RestoredAt is { } back ? ("Back since", At(back)) : ("Expected back", At(i.ExpectedEndAt)),
            ("Advice", open ? i.Advice : null),
            ("Notice no.", i.InterruptionNumber),
        }.Where(r => !string.IsNullOrWhiteSpace(r.Value)).ToList();
        var why = $"You receive this because this address is on a water account with {place}. To stop emails about water interruptions, tell the office.";

        static string E(string text) => WebUtility.HtmlEncode(text).Replace("\n", "<br>");
        var html = $"<p><strong>{E(title)}</strong><br>{E(place)}</p><p>{E(lead)}</p><table cellpadding=\"4\" style=\"border-collapse:collapse\">"
            + string.Concat(rows.Select(r => $"<tr><td style=\"color:#666;vertical-align:top\">{E(r.Label)}</td><td>{E(r.Value!)}</td></tr>"))
            + $"</table><p style=\"color:#666\">{E(why)}</p>";
        var text = $"{title}\n{place}\n\n{lead}\n\n{string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}"))}\n\n{why}";
        var subject = $"{title} · {place}";
        return new ReportEmail(to, place, subject.Length > 200 ? subject[..200] : subject, html, text, null);
    }
}
