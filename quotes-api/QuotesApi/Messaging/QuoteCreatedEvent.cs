namespace QuotesApi.Messaging;

/// <summary>The message sent when a quote is created. EventId becomes the MessageId.</summary>
public sealed record QuoteCreatedEvent(Guid EventId, int QuoteId, string Author, DateTime OccurredAt);
