using MassTransit;
using Onepunch.Common.Lib.DTO;
using Onepunch.Common.Lib.Subscriptions;

namespace WaterWorks.Api.Messaging;

/// <summary>
/// An account's subscription changed (Tenant Service's SubscriptionChanged). Its companies' cached plans are dropped, and
/// those that now have Water Works get their starting data: a company created without it takes it this way. Idempotent.
/// </summary>
public sealed class SubscriptionChangedWorker(IEntitlementProvider entitlements, LocationInitializer locations, ILogger<SubscriptionChangedWorker> logger)
    : IConsumer<SubscriptionChanged>
{
    public async Task Consume(ConsumeContext<SubscriptionChanged> context)
    {
        var tenants = context.Message.TenantIds.Where(id => id != Guid.Empty).Distinct().ToList();
        await entitlements.InvalidateAsync(tenants);

        // One company's trouble must not keep the others waiting; the message is then tried again for it.
        var failures = new List<Exception>();
        foreach (var id in tenants)
        {
            try
            {
                var plan = await entitlements.GetAsync(id, context.CancellationToken);
                // With Tenant Service out of reach the answer is "everything allowed", which says nothing about Water Works.
                if (plan.Status == "Unavailable") throw new InvalidOperationException($"The plan of company {id} could not be read.");
                if (plan.HasFeature(EntitlementKeys.WaterWorksCore) && !plan.IsReadOnly && !plan.IsBlocked)
                    await locations.InitializeAsync(id, context.CancellationToken);
            }
            catch (Exception ex) when (!context.CancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Company {TenantId} was not set up after its subscription changed", id);
                failures.Add(ex);
            }
        }
        if (failures.Count > 0) throw new AggregateException("Some companies were not set up.", failures);
    }
}

public sealed class SubscriptionChangedWorkerDefinition : ConsumerDefinition<SubscriptionChangedWorker>
{
    public SubscriptionChangedWorkerDefinition() => EndpointName = "waterworks-subscription-changed-que";
}
