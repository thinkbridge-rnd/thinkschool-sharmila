using Azure.Messaging.ServiceBus;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Messaging;
using QuotesApi.Models;

namespace QuotesWorker;

/// <summary>
/// Reads one subscription. Each message is handled once, even if it is delivered twice.
/// Run this program two times and both copies share the messages (competing consumers).
/// </summary>
public abstract class QuoteEventWorker(
    string subscription,
    ServiceBusClient client,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger logger) : BackgroundService
{
    // SQL Server error numbers for "this key already exists".
    private const int UniqueIndexViolation = 2601;
    private const int PrimaryKeyViolation = 2627;

    protected ILogger Logger { get; } = logger;

    /// <summary>The real job. An exception here means "failed, try again".</summary>
    protected abstract Task HandleAsync(QuoteCreatedEvent quoteEvent, QuotesDbContext db, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var topic = configuration["ServiceBus:TopicName"] ?? "quote-events";

        await using var processor = client.CreateProcessor(topic, subscription, new ServiceBusProcessorOptions
        {
            // Our code decides when a message is done, not the library.
            AutoCompleteMessages = false,
            MaxConcurrentCalls = 1
        });
        processor.ProcessMessageAsync += OnMessageAsync;
        processor.ProcessErrorAsync += OnErrorAsync;

        await processor.StartProcessingAsync(stoppingToken);
        Logger.LogInformation("[{Subscription}] Worker {WorkerId} started", subscription, Environment.ProcessId);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown (Ctrl+C).
        }

        // Waits for the message being handled right now to finish.
        await processor.StopProcessingAsync(CancellationToken.None);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var message = args.Message;
        try
        {
            var isNew = await ProcessOnceAsync(message);
            await args.CompleteMessageAsync(message);

            if (isNew)
                Logger.LogInformation("[{Subscription}] Worker {WorkerId}: message {MessageId} done",
                    subscription, Environment.ProcessId, message.MessageId);
            else
                Logger.LogWarning("[{Subscription}] Worker {WorkerId}: message {MessageId} already processed, skipped",
                    subscription, Environment.ProcessId, message.MessageId);
        }
        catch (Exception ex)
        {
            // Give the message back. After 3 failed deliveries Service Bus moves it to the dead-letter queue.
            Logger.LogError("[{Subscription}] Worker {WorkerId}: message {MessageId} failed, attempt {Attempt}: {Error}",
                subscription, Environment.ProcessId, message.MessageId, message.DeliveryCount, ex.Message);
            await args.AbandonMessageAsync(message);
        }
    }

    /// <summary>Returns false when this subscription has already handled the message.</summary>
    private async Task<bool> ProcessOnceAsync(ServiceBusReceivedMessage message)
    {
        // A message that has started is allowed to finish, also during shutdown.
        var ct = CancellationToken.None;

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        if (await db.ProcessedMessages.AnyAsync(
                m => m.MessageId == message.MessageId && m.Subscription == subscription, ct))
            return false;

        var quoteEvent = message.Body.ToObjectFromJson<QuoteCreatedEvent>();
        if (quoteEvent is null || quoteEvent.QuoteId <= 0)
            throw new InvalidOperationException("The message has no valid QuoteId.");

        // One transaction: the "done" mark and the database work are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        db.ProcessedMessages.Add(new ProcessedMessage
        {
            MessageId = message.MessageId,
            Subscription = subscription,
            ProcessedAt = DateTime.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is SqlException { Number: UniqueIndexViolation or PrimaryKeyViolation })
        {
            // Another worker handled the same message at the same moment.
            return false;
        }

        await HandleAsync(quoteEvent, db, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        Logger.LogError(args.Exception, "[{Subscription}] Service Bus error", subscription);
        return Task.CompletedTask;
    }
}
