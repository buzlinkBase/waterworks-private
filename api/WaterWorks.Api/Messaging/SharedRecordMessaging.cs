using System.Text.Json;
using BuzlinkRepository;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib.DTO;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Shared;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Messaging;

/// <summary>
/// Sends the changes to shared records a few seconds after they were saved, oldest first, and links a location the first time it
/// is seen set up. What can't be sent stays and is tried again; sending one twice changes nothing.
/// </summary>
public sealed class SharedRecordSender(IServiceScopeFactory scopes, ILogger<SharedRecordSender> logger) : BackgroundService
{
    private const int Batch = 200;
    public const string TenantHeader = "X-Tenant-ID";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await LinkAsync(stoppingToken);
                while (await SendAsync(stoppingToken) == Batch) { }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "Shared record changes could not be sent; they are tried again"); }
        }
    }

    public async Task LinkAsync(CancellationToken token)
    {
        List<Guid> companies;
        using (var scope = scopes.CreateScope())
            // No current company here, so this reads across all of them; only the ids are taken.
            companies = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().LocationProfiles.AsNoTracking()
                .Where(p => p.SetupState == LocationSetupState.Completed && (p.SharedLinkedAt == null || p.ItemsLinkedAt == null || p.AssetsLinkedAt == null)).Select(p => p.TenantId).ToListAsync(token);
        foreach (var id in companies)
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(id);
            await scope.ServiceProvider.GetRequiredService<ISharedRecordLink>().LinkAsync(request => PublishAsync(scope.ServiceProvider, request, id, token), token);
        }
    }

    public async Task<int> SendAsync(CancellationToken token)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WaterWorksContext>();
        var due = await db.SharedChanges.AsNoTracking().OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(Batch).ToListAsync(token);
        foreach (var change in due)
        {
            var message = JsonSerializer.Deserialize<MasterRecordChanged>(change.Message)! with { TenantId = change.TenantId };
            await PublishAsync(scope.ServiceProvider, message, change.TenantId, token);
            await db.SharedChanges.Where(c => c.Id == change.Id).ExecuteDeleteAsync(token);
        }
        return due.Count;
    }

    private static async Task PublishAsync<T>(IServiceProvider services, T message, Guid tenantId, CancellationToken token) where T : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await services.GetRequiredService<IPublishEndpoint>().Publish(message, c => c.Headers.Set(TenantHeader, tenantId.ToString()), timeout.Token);
    }
}

/// <summary>Takes the changes made in the Admin app and the other products to consumers, items, assets, and the employees in the crews.</summary>
public sealed class SharedRecordWorker(ITenantProvider tenant, ISharedRecordLink receiver, ILogger<SharedRecordWorker> logger)
    : IConsumer<MasterRecordChanged>, IConsumer<EmployeeChanged>
{
    public Task Consume(ConsumeContext<MasterRecordChanged> context) =>
        Enter(context, context.Message.TenantId) ? receiver.ApplyAsync(context.Message, context.CancellationToken) : Task.CompletedTask;

    public Task Consume(ConsumeContext<EmployeeChanged> context)
    {
        var (change, e) = (context.Message, context.Message.Employee);
        if (!Enter(context, change.TenantId)) return Task.CompletedTask;
        var name = string.Join(' ', new[] { e.FirstName, e.MiddleName, e.LastName, e.Suffix }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return receiver.ApplyAsync(new EmployeeUpdate(e.Id, name, change.Deleted || e.IsSeparated, change.OccurredAtUtc), context.CancellationToken);
    }

    // The header names the company the message is about; one that names another is refused.
    private bool Enter(ConsumeContext context, Guid tenantId)
    {
        if (tenantId == Guid.Empty || !Guid.TryParse(context.Headers.Get<string>(SharedRecordSender.TenantHeader), out var header) || header != tenantId)
        {
            logger.LogWarning("A shared record message for {Tenant} was refused: it doesn't match its tenant header", tenantId);
            return false;
        }
        tenant.SetTenantId(tenantId);
        return true;
    }
}

public sealed class SharedRecordWorkerDefinition : ConsumerDefinition<SharedRecordWorker>
{
    public SharedRecordWorkerDefinition()
    {
        EndpointName = "waterworks-shared-records-que";
        // In the order sent: an item follows its unit and category, and an edit names only the fields it changed.
        ConcurrentMessageLimit = 1;
    }
}
