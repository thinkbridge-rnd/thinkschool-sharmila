namespace QuotesApi.Time;

/// <summary>
/// The app asks this for "what time is it now?" instead of calling DateTime.UtcNow directly.
/// In production it returns the real time (SystemClock). In tests we pass a fake clock
/// that always returns the same fixed time, so the result is predictable.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
