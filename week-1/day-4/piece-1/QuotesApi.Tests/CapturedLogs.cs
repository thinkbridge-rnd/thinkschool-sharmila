using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace QuotesApi.Tests;

public sealed record CapturedLog(string Category, LogLevel Level, EventId EventId, string Message);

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
            entries.Enqueue(new CapturedLog(category, logLevel, eventId, formatter(state, exception)));
    }
}
