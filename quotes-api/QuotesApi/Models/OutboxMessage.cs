namespace QuotesApi.Models;

/// <summary>One row = "tell Service Bus about this quote".</summary>
public class OutboxMessage
{
    public const int MaxTypeLength = 100;

    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Type { get; init; }

    // EF fills QuoteId from Quote when both are saved together.
    public int QuoteId { get; init; }
    public Quote Quote { get; init; } = null!;

    public required string Author { get; init; }
    public DateTime CreatedAt { get; init; }

    /// <summary>Null means "not sent yet".</summary>
    public DateTime? SentAt { get; set; }
}
