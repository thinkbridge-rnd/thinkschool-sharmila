// Not used any more (Week 4 day 2 piece 1): replaced by the QuotesWorker project,
// which reads from Azure Service Bus. Kept to compare with the in-memory version.
namespace QuotesApi.BackgroundJobs;

/// <summary>
/// Runs for as long as the app runs and does the queued jobs one by one.
/// The notification is simulated: a 5-second delay and a log line, no real message is sent.
/// </summary>
public sealed class NotificationWorker : BackgroundService
{
    private static readonly TimeSpan SimulatedWork = TimeSpan.FromSeconds(5);

    private readonly NotificationQueue _queue;
    private readonly ILogger<NotificationWorker> _logger;

    public NotificationWorker(NotificationQueue queue, ILogger<NotificationWorker> logger)
    {
        _queue = queue;
        _logger = logger;
    }

    // stoppingToken is cancelled when the app is shutting down (e.g. Ctrl+C).
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Notification worker started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job = await _queue.DequeueAsync(stoppingToken);

                _logger.LogInformation("Sending notification for quote {QuoteId}", job.QuoteId);

                // Not stoppingToken: a job that has started is allowed to finish.
                // The host waits up to 30 seconds (the default) for this before it stops.
                await Task.Delay(SimulatedWork, CancellationToken.None);

                _logger.LogInformation("Notification sent for quote {QuoteId} (simulated)", job.QuoteId);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown while waiting for a job: leave the loop.
                break;
            }
            catch (Exception ex)
            {
                // One failed job must not stop the worker. Log it and go on with the next one.
                _logger.LogError(ex, "Notification job failed");
            }
        }

        _logger.LogInformation("Notification worker stopped");
    }
}
