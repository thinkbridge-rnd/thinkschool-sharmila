using QuotesApi.Time;

namespace Tests.Domain;

/// <summary>
/// AddItem needs a clock. These tests do not care about the time,
/// so this clock always returns the same fixed moment.
/// </summary>
internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow { get; } = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
}
