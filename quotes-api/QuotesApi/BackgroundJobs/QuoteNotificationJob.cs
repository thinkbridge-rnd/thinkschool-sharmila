namespace QuotesApi.BackgroundJobs;

/// <summary>
/// One piece of background work: "send the notification for this quote".
/// It carries only the id, because that is all the worker needs.
/// </summary>
public sealed record QuoteNotificationJob(int QuoteId);
