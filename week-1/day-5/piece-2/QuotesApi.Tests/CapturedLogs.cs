using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace QuotesApi.Tests;

/// <param name="Properties">The structured values of the line (e.g. QuoteId, TraceId, UserId).
/// These are what App Insights shows in customDimensions.</param>
public sealed record CapturedLog(
    string Category, LogLevel Level, EventId EventId, string Message,
    IReadOnlyDictionary<string, object?> Properties);

/// <summary>
/// A logger provider that keeps every log line in memory, so a test can check that
/// the app wrote a log (for example the security event for refresh token reuse).
/// </summary>
public sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> _entries = new();

    public IReadOnlyList<CapturedLog> Entries => _entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new ListLogger(categoryName, _entries);

    public void Dispose() { }

    private sealed class ListLogger(string category, ConcurrentQueue<CapturedLog> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new CapturedLog(
                category, logLevel, eventId, formatter(state, exception), PropertiesOf(state)));

        // Serilog passes the line's properties as a list of key/value pairs.
        // The last value wins if a key appears twice.
        private static IReadOnlyDictionary<string, object?> PropertiesOf<TState>(TState state)
        {
            var properties = new Dictionary<string, object?>();
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                foreach (var (key, value) in pairs)
                    properties[key] = value;
            }
            return properties;
        }
    }
}
