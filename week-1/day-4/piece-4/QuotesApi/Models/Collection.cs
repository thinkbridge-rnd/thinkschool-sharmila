using QuotesApi.Time;

namespace QuotesApi.Models;

/// <summary>
/// Aggregate root: a named, shareable set of quotes owned by a user.
/// Every change to the collection (and its items) must go through the methods
/// on this class, so the rules below can never be skipped.
/// </summary>
public class Collection
{
    public const int MinNameLength = 3;
    public const int MaxNameLength = 80;
    public const int MaxItems = 50;

    // The real list is private. Outside code only sees a read-only view,
    // so nobody can call .Add() on it and bypass AddItem().
    private readonly List<CollectionItem> _items = new();

    // Used only by EF Core when it loads a collection from the database.
    private Collection() { }

    public Collection(string? name, string? ownerId)
    {
        Name = ValidateName(name);

        if (string.IsNullOrWhiteSpace(ownerId))
            throw new DomainException("OwnerId is required.");

        OwnerId = ownerId.Trim();
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string OwnerId { get; private set; } = string.Empty;

    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    /// <param name="clock">
    /// Where "now" comes from. EF Core creates Collection objects itself, so we cannot
    /// constructor-inject the clock here; the caller passes it in instead.
    /// </param>
    public void AddItem(int quoteId, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (quoteId <= 0)
            throw new DomainException("QuoteId must be a positive number.");

        if (Contains(quoteId))
            throw new DomainException($"Quote {quoteId} is already in this collection.");

        if (_items.Count >= MaxItems)
            throw new DomainException($"A collection cannot contain more than {MaxItems} quotes.");

        // .UtcDateTime keeps the stored type as DateTime, so the database schema
        // does not change and no new migration is needed.
        _items.Add(new CollectionItem(quoteId, clock.UtcNow.UtcDateTime));
    }

    /// Is this quote already in the collection?</summary>
    public bool Contains(int quoteId) => _items.Any(item => item.QuoteId == quoteId);

    /// <summary>
    /// Removes a quote from the collection. Removing a quote that is not there
    /// breaks a rule, so it throws instead of quietly doing nothing.
    /// </summary>
    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(item => item.QuoteId == quoteId)
            ?? throw new DomainException($"Quote {quoteId} is not in this collection.");

        _items.Remove(item);
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length < MinNameLength || trimmed.Length > MaxNameLength)
            throw new DomainException(
                $"Collection name must be between {MinNameLength} and {MaxNameLength} characters (not counting leading/trailing spaces).");

        return trimmed;
    }
}
