namespace QuotesApi.Time;

/// <summary>
/// Production clock: returns the real current UTC time.
/// It has no fields and no state, so one shared instance is safe for the whole app
/// (registered as a Singleton).
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
