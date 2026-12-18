using System.Diagnostics;

namespace QuotesApi.Telemetry;

/// <summary>
/// The one ActivitySource for the app's own (custom) spans.
/// Automatic instrumentation only sees ASP.NET Core requests, EF Core queries and HttpClient calls.
/// Any other work that takes real time gets a span from this source, so it shows up
/// in the trace with a name instead of as an unexplained gap.
/// </summary>
public static class QuotesTelemetry
{
    // The service name shown in Jaeger / the Aspire dashboard.
    public const string ServiceName = "QuotesApi";

    // Program.cs registers this name with .AddSource(SourceName).
    // Without that line nobody listens to the source and StartActivity returns null.
    public const string SourceName = "QuotesApi";

    // One static instance for the whole app: an ActivitySource is cheap to use but should
    // not be created per request.
    public static readonly ActivitySource Source = new(SourceName);
}
