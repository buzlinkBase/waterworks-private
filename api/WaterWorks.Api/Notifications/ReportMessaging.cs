using BuzlinkRepository;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib.DTO;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Core.Common;
using WaterWorks.Core.Reports;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Notifications;

public static class ReportMessaging
{
    /// <summary>The emails are NotificationApi's, reached through the broker. Without one nothing is sent, and asking to says so.</summary>
    public static void AddReportMessaging(this WebApplicationBuilder builder, bool hasBroker)
    {
        if (hasBroker)
        {
            builder.Services.AddScoped<IReportMailer, RabbitReportMailer>();
            builder.Services.AddHostedService<ScheduledReportWorker>();
            builder.Services.AddHostedService<InterruptionEmailWorker>();
        }
        else builder.Services.AddScoped<IReportMailer, NoReportMailer>();
    }
}

public sealed class NoReportMailer : IReportMailer
{
    public bool IsReady => false;
    public Task SendAsync(IReadOnlyList<ReportEmail> emails, CancellationToken token) => throw new RuleException("Email is not set up on this server.");
}

public sealed class RabbitReportMailer(ISendEndpointProvider endpoints) : IReportMailer
{
    private static readonly Uri Destination = new("exchange:notification-send-email-que");

    public async Task SendAsync(IReadOnlyList<ReportEmail> emails, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        var endpoint = await endpoints.GetSendEndpoint(Destination);
        foreach (var e in emails)
        {
            await endpoint.Send(new SendEmailRequested
            {
                To = e.To, FromName = e.FromName, Subject = e.Subject, HtmlBody = e.Html, TextBody = e.Text, Source = "waterworks",
                Attachments = e.File is { } f ? [new SendEmailAttachment { FileName = f.FileName, ContentType = f.ContentType, Content = f.Content }] : null,
            }, timeout.Token);
        }
    }
}

/// <summary>Every five minutes, sends the scheduled reports that are due in each location.</summary>
public sealed class ScheduledReportWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ScheduledReportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "The scheduled reports sweep failed"); }
        }
    }

    public async Task SweepAsync(CancellationToken token)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        List<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // No current location here, so this reads across all of them; only the ids are taken.
            tenants = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().ReportSchedules.AsNoTracking()
                .Where(s => s.IsActive && s.DueAt <= now).Select(s => s.TenantId).Distinct().ToListAsync(token);
        }

        foreach (var id in tenants.Where(t => t != Guid.Empty))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(id);
                // Nothing leaves a location whose plan lapsed, lacks Water Works or could not be read; it waits until that changes.
                var plan = await scope.ServiceProvider.GetRequiredService<IEntitlementProvider>().GetAsync(id, token);
                if (plan.Status == "Unavailable" || plan.IsReadOnly || plan.IsBlocked || !plan.HasFeature(EntitlementKeys.WaterWorksCore)) continue;
                await scope.ServiceProvider.GetRequiredService<IReportScheduleService>().RunDueAsync(token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { logger.LogError(ex, "Scheduled reports failed for location {TenantId}", id); }
        }
    }
}
