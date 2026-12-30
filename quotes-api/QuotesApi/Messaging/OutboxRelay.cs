using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Time;

namespace QuotesApi.Messaging;

/// <summary>Sends the unsent outbox messages to Service Bus and marks them as sent.</summary>
public sealed class OutboxRelay(
    IServiceScopeFactory scopeFactory,
    IQuoteEventPublisher publisher,
    IClock clock,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            do
            {
                try
                {
                    await SendPendingAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // SentAt is still null, so the message is tried again next time.
                    logger.LogError(ex, "Outbox relay failed. It will try again.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    /// <summary>Sends one batch, oldest first. Public so a test can run it directly.</summary>
    public async Task SendPendingAsync(CancellationToken ct)
    {
        // The relay lives as long as the app, but a DbContext must be short-lived.
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        var pending = await db.OutboxMessages
            .Where(m => m.SentAt == null)
            .OrderBy(m => m.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var message in pending)
        {
            // The same Id every time, so the workers can skip a duplicate.
            // SQL Server does not store "UTC", so we set it again.
            await publisher.PublishAsync(
                new QuoteCreatedEvent(message.Id, message.QuoteId, message.Author,
                    DateTime.SpecifyKind(message.CreatedAt, DateTimeKind.Utc)),
                ct);

            // Only after a successful send. A crash before this save sends it again.
            message.SentAt = clock.UtcNow.UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
    }
}
