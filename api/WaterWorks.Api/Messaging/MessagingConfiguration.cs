using MassTransit;

namespace WaterWorks.Api.Messaging;

/// <summary>The message broker: what Water Works listens to. Approval emails are sent through it too.</summary>
public static class MessagingConfiguration
{
    /// <summary>Connects to the broker when the settings name one. Returns whether they do.</summary>
    public static bool AddWaterWorksMessaging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<LocationInitializer>();
        builder.Services.AddSingleton<Filters.LocationReadiness>();
        builder.Services.AddHostedService<LocationCatchUpWorker>();
        builder.Services.AddHostedService<Notifications.MaintenancePlanWorker>();
        if (builder.Configuration["RabbitMqSettings:Uri"] is not { Length: > 0 } uri) return false;

        builder.Services.AddHostedService<SharedRecordSender>();
        builder.Services.AddMassTransit(x =>
        {
            x.AddWaterWorksConsumers();
            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(new Uri(uri));
                // As the other services: a failed message is tried again, then kept in the queue's _error queue.
                cfg.UseMessageRetry(r => r.Exponential(5, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(10)));
                cfg.ConfigureEndpoints(context);
            });
        });
        return true;
    }

    public static void AddWaterWorksConsumers(this IBusRegistrationConfigurator x)
    {
        x.AddConsumer<TenantInitConfigWorker, TenantInitConfigWorkerDefinition>();
        x.AddConsumer<SubscriptionChangedWorker, SubscriptionChangedWorkerDefinition>();
        x.AddConsumer<SharedRecordWorker, SharedRecordWorkerDefinition>();
    }
}
