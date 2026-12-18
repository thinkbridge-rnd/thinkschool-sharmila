using QuotesApi.Time;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Test clock that the app gets instead of SystemClock.
/// It always returns the same time, so "now" never moves during a test.
/// Advance() lets a test move time forward on purpose (e.g. to expire a refresh token).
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
