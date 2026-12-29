namespace QuotesApi.Models;

/// <summary>Written by the audit worker when a quote is created.</summary>
public class AuditEntry
{
    public const int MaxActionLength = 50;

    public int Id { get; init; }
    public required string Action { get; init; }
    public int QuoteId { get; init; }
    public DateTime OccurredAt { get; init; }
}
