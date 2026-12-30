using Azure.Messaging.ServiceBus;

namespace QuotesApi.Messaging;

public static class MessagingExtensions
{
    /// <summary>Uses the real publisher when a connection string is set, otherwise the disabled one.</summary>
    public static IServiceCollection AddQuoteMessaging(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ServiceBus");
        if (string.IsNullOrWhiteSpace(connectionString))
            return services.AddSingleton<IQuoteEventPublisher, DisabledQuoteEventPublisher>();

        // One client for the whole app: it keeps its connection open and is safe to share.
        services.AddSingleton(_ => new ServiceBusClient(connectionString));

        // Only here: without Service Bus the relay would mark messages as sent when nothing was sent.
        services.AddHostedService<OutboxRelay>();
        return services.AddSingleton<IQuoteEventPublisher, ServiceBusQuoteEventPublisher>();
    }
}
