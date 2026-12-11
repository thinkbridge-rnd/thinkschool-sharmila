using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace QuotesApi.Tests;

/// <param name="Properties">The structured values of the line (e.g. QuoteId) plus the values of
/// every open logging scope (e.g. TraceId, UserId). App Insights shows the same values in customDimensions.</param>
public sealed record CapturedLog(
    string Category, LogLevel Level, EventId EventId, string Message,
    IReadOnlyDictionary<string, object?> Properties);

/// <summary>
/// A logger provider that keeps every log line in memory, so a test can check that
/// the app wrote a log (for example the security event for refresh token reuse).
/// It receives the lines the same way the App Insights (OpenTelemetry) provider does:
/// as one provider of the normal .NET logging pipeline, with the same scopes.
/// </summary>
public sealed class CapturedLogs : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<CapturedLog> _entries = new();

    // The logging pipeline hands every provider the scopes opened with BeginScope.
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public IReadOnlyList<CapturedLog> Entries => _entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new ListLogger(categoryName, _entries, this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose() { }

    private sealed class ListLogger(string category, ConcurrentQueue<CapturedLog> entries, CapturedLogs owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new CapturedLog(
                category, logLevel, eventId, formatter(state, exception), PropertiesOf(state)));

        // Scope values first, then the line's own values. The last value wins if a key appears twice.
        private IReadOnlyDictionary<string, object?> PropertiesOf<TState>(TState state)
        {
            var properties = new Dictionary<string, object?>();
            owner._scopes.ForEachScope((scope, props) => AddPairs(scope, props), properties);
            AddPairs(state, properties);
            return properties;
        }

        private static void AddPairs(object? source, Dictionary<string, object?> properties)
        {
            if (source is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                foreach (var (key, value) in pairs)
                    properties[key] = value;
            }
        }
    }
}
