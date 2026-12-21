using System.Net.Http.Json;
using BuzlinkRepository;
using MassTransit;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib;
using Onepunch.Common.Lib.DTO;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Approvals;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Notifications;

public static class ApprovalMessaging
{
    public static void AddApprovalMessaging(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;
        var apiKey = config["ApiServices:TenantServiceApiKey"];

        var http = services.AddHttpClient<IMemberDirectory, TenantServiceMemberDirectory>(c =>
        {
            c.BaseAddress = new Uri(config["ApiServices:TenantService"]!.TrimEnd('/') + "/");
            c.Timeout = TimeSpan.FromSeconds(10);
        });
        http.AddHmacSigning(apiKey, TenantServicePermissionSource.ApiKeyHeader);

        services.AddScoped<ApprovalOutbox>();
        services.AddScoped<IApprovalOutbox>(p => p.GetRequiredService<ApprovalOutbox>());

        // Only sends: the emails are NotificationApi's. Without a broker address nothing is sent.
        if (config["RabbitMqSettings:Uri"] is { Length: > 0 } uri)
        {
            services.AddMassTransit(x => x.UsingRabbitMq((_, cfg) => cfg.Host(new Uri(uri))));
            services.AddScoped<IApprovalSender, RabbitApprovalSender>();
            services.AddHostedService<ApprovalReminderWorker>();
        }
        else services.AddScoped<IApprovalSender, NoApprovalSender>();
    }
}

/// <summary>Asks Tenant Service who belongs to the location; kept for the length of one request.</summary>
public sealed class TenantServiceMemberDirectory(HttpClient http, ITenantProvider tenant, ILogger<TenantServiceMemberDirectory> logger) : IMemberDirectory
{
    private (Guid Tenant, IReadOnlyList<Member> Members)? _cached;

    public async Task<IReadOnlyList<Member>> GetAsync(CancellationToken token)
    {
        var id = tenant.TenantId;
        if (_cached is { } cached && cached.Tenant == id) return cached.Members;
        try
        {
            var response = await http.GetFromJsonAsync<ResponseModel<List<Member>>>($"api/v1/internal/members/tenants/{id}", token);
            _cached = (id, response?.Data ?? []);
            return _cached.Value.Members;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !token.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Members of location {TenantId} could not be read from Tenant Service", id);
            return [];
        }
    }
}

public sealed class ApprovalOutbox : IApprovalOutbox
{
    private readonly List<ApprovalNotice> _notices = [];

    public void Add(ApprovalNotice notice) => _notices.Add(notice);

    /// <summary>What to send: one notice per recipient, kind and status, so a bulk listing is one email.</summary>
    public IReadOnlyList<ApprovalNotice> Take()
    {
        var grouped = _notices.GroupBy(n => (n.RecipientUserId, n.Type, n.Status))
            .Select(g => g.Count() == 1 ? g.First() : g.First() with { Note = $"{g.Count()} requests are waiting.", Step = null, Steps = null })
            .ToList();
        _notices.Clear();
        return grouped;
    }
}

public interface IApprovalSender
{
    Task SendAsync(ApprovalOutbox outbox, Guid tenantId, CancellationToken token);
}

public sealed class NoApprovalSender : IApprovalSender
{
    public Task SendAsync(ApprovalOutbox outbox, Guid tenantId, CancellationToken token)
    {
        outbox.Take();
        return Task.CompletedTask;
    }
}

public sealed class RabbitApprovalSender(ISendEndpointProvider endpoints, ILogger<RabbitApprovalSender> logger) : IApprovalSender
{
    // Sent to NotificationApi's queue only, never published: HRIS also listens for this message type to push
    // to its own users, and must not receive Water Works notices. "exchange:" leaves the queue's own settings alone.
    private static readonly Uri Destination = new("exchange:notification-approval-que");

    public async Task SendAsync(ApprovalOutbox outbox, Guid tenantId, CancellationToken token)
    {
        var notices = outbox.Take();
        if (notices.Count == 0) return;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var endpoint = await endpoints.GetSendEndpoint(Destination);
            foreach (var n in notices)
            {
                await endpoint.Send(new ApprovalNotificationRequested
                {
                    RecipientEmail = n.RecipientEmail, RecipientName = n.RecipientName, RecipientUserId = n.RecipientUserId,
                    ApplicationTypeLabel = ApprovalTypes.Of(n.Type).Label, ApplicationType = n.Type.ToString(), ApplicantName = n.RequesterName,
                    StatusLabel = n.Status, StepNumber = n.Step, TotalSteps = n.Steps, Note = n.Note,
                    ApplicationId = n.RequestId, ApprovalInstanceId = n.InstanceId, DeliverEmail = true, DeliverPush = false,
                }, context => context.Headers.Set("X-Tenant-ID", tenantId.ToString()), timeout.Token);
            }
        }
        catch (Exception ex)
        {
            // The decision is already saved: a mail that can't go out must not fail it.
            logger.LogError(ex, "Approval notices for location {TenantId} could not be sent", tenantId);
        }
    }
}

/// <summary>After an action succeeded (and so saved), sends the notices it collected.</summary>
public sealed class SendApprovalNoticesFilter(ApprovalOutbox outbox, IApprovalSender sender, ITenantProvider tenant) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is null) await sender.SendAsync(outbox, tenant.TenantId, CancellationToken.None);
    }
}

/// <summary>Once an hour, sends the reminders and escalations due in every location that has requests waiting.</summary>
public sealed class ApprovalReminderWorker(IServiceScopeFactory scopes, ILogger<ApprovalReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "The approval reminder sweep failed"); }
        }
    }

    private async Task SweepAsync(CancellationToken token)
    {
        List<Guid> tenants;
        using (var scope = scopes.CreateScope())
        {
            // No current location here, so this reads across all of them; only the ids are taken.
            tenants = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().ApprovalInstances.AsNoTracking()
                .Where(i => i.State == ApprovalState.InProgress && i.WorkflowId != null).Select(i => i.TenantId).Distinct().ToListAsync(token);
        }

        foreach (var id in tenants.Where(t => t != Guid.Empty))
        {
            try
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(id);
                await scope.ServiceProvider.GetRequiredService<IApprovalEngine>().SweepAsync(token);
                await scope.ServiceProvider.GetRequiredService<IApprovalSender>().SendAsync(scope.ServiceProvider.GetRequiredService<ApprovalOutbox>(), id, token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { logger.LogError(ex, "Approval reminders failed for location {TenantId}", id); }
        }
    }
}
