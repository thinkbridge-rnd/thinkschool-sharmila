using System.Threading.Channels;

namespace QuotesApi.BackgroundJobs;

/// <summary>
/// The waiting line between the POST endpoint (adds jobs) and NotificationWorker (takes jobs).
/// It lives in memory only: jobs still waiting when the app stops are lost.
/// </summary>
public sealed class NotificationQueue
{
    // At most 100 jobs can wait, so the queue can never fill up the memory.
    // When it is full, EnqueueAsync waits until there is a free place.
    private const int Capacity = 100;

    private readonly Channel<QuoteNotificationJob> _channel =
        Channel.CreateBounded<QuoteNotificationJob>(Capacity);

    public ValueTask EnqueueAsync(QuoteNotificationJob job, CancellationToken ct) =>
        _channel.Writer.WriteAsync(job, ct);

    // Waits (without blocking a thread) until a job arrives or ct is cancelled.
    public ValueTask<QuoteNotificationJob> DequeueAsync(CancellationToken ct) =>
        _channel.Reader.ReadAsync(ct);
}
