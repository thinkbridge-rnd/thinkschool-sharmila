namespace QuotesApi.Models;

/// <summary>One row = "this subscription has already handled this message".</summary>
public class ProcessedMessage
{
    public const int MaxMessageIdLength = 128;
    public const int MaxSubscriptionLength = 50;

    public required string MessageId { get; init; }
    public required string Subscription { get; init; }
    public DateTime ProcessedAt { get; init; }
}
