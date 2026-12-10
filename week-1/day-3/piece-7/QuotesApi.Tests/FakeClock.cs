using QuotesApi.Time;

namespace QuotesApi.Tests;

/// <summary>
/// Test clock: always returns the time we give it, so tests are predictable.
/// Advance() lets a test move time forward on purpose.
/// </summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset start)
    {
        UtcNow = start;
    }

    public DateTimeOffset UtcNow { get; private set; }

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}
