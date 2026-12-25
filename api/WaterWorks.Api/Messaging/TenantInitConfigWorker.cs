using MassTransit;
using Onepunch.Common.Lib.DTO;
using Onepunch.Common.Lib.Security;

namespace WaterWorks.Api.Messaging;

/// <summary>
/// A company was created (Tenant Service's TenantCreationCompleted): when it was created with Water Works, its
/// starting data is generated, as HRIS does for its own. Idempotent: a redelivery adds nothing.
/// </summary>
public sealed class TenantInitConfigWorker(LocationInitializer locations) : IConsumer<TenantCreationCompleted>
{
    public Task Consume(ConsumeContext<TenantCreationCompleted> context)
    {
        var message = context.Message;
        // No products named means HRIS alone, and HrisOnly is a company asking again for HRIS only.
        var forWaterWorks = !message.HrisOnly && message.Products.Contains(PermissionProducts.WaterWorks, StringComparer.OrdinalIgnoreCase);
        return forWaterWorks ? locations.InitializeAsync(message.TenantId, context.CancellationToken) : Task.CompletedTask;
    }
}

public sealed class TenantInitConfigWorkerDefinition : ConsumerDefinition<TenantInitConfigWorker>
{
    public TenantInitConfigWorkerDefinition() => EndpointName = "waterworks-tenant-default-config-que";
}
