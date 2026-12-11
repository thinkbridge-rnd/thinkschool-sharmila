using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Telemetry;

namespace QuotesApi.Tests;

/// <summary>
/// Checks the OpenTelemetry part of the app without Jaeger or Aspire:
/// - the login endpoint creates the custom "verify-password" span, nested inside the request,
/// - the span has the expected tags and never contains the email,
/// - the traceId in an error response is the OpenTelemetry TraceId of the request.
///
/// Each request is sent with our own W3C "traceparent" header, so we know its TraceId in advance.
/// That way the test finds its own spans even when other tests run in parallel.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class TracingTests : IDisposable
{
    private readonly SqlServerFixture _sqlServer;

    // Every span from our ActivitySource that finishes while the test runs.
    private readonly ConcurrentQueue<Activity> _spans = new();
    private readonly ActivityListener _listener;

    public TracingTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;

        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == QuotesTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => _spans.Enqueue(activity)
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() => _listener.Dispose();

    [Fact]
    public async Task Login_creates_a_verify_password_span_inside_the_request()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var traceId = ActivityTraceId.CreateRandom();

        var response = await client.SendAsync(
            LoginRequestWithTraceId(AuthTestApp.Email, AuthTestApp.Password, traceId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var span = Assert.Single(_spans, s => s.OperationName == "verify-password" && s.TraceId == traceId);
        // It has a parent (the ASP.NET Core request span), so it is nested, not a separate trace.
        Assert.NotEqual(default, span.ParentSpanId);
        Assert.Equal<object?>(true, span.GetTagItem("auth.user_found"));
        Assert.Equal<object?>("success", span.GetTagItem("auth.result"));
        Assert.NotNull(span.GetTagItem("user.id"));
        // Personal data must not end up in traces.
        Assert.DoesNotContain(span.TagObjects, tag => tag.Value?.ToString() == AuthTestApp.Email);
    }

    [Fact]
    public async Task Login_with_an_unknown_email_records_a_failed_verify_password_span()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var traceId = ActivityTraceId.CreateRandom();

        var response = await client.SendAsync(
            LoginRequestWithTraceId("nobody@example.com", "some password", traceId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var span = Assert.Single(_spans, s => s.OperationName == "verify-password" && s.TraceId == traceId);
        Assert.Equal<object?>(false, span.GetTagItem("auth.user_found"));
        Assert.Equal<object?>("failure", span.GetTagItem("auth.result"));
        Assert.Null(span.GetTagItem("user.id"));
    }

    [Fact]
    public async Task Error_response_traceId_is_the_OpenTelemetry_TraceId()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        var traceId = ActivityTraceId.CreateRandom();

        // A 2-character name breaks the collection's 3-80 rule, so the Collection throws a
        // DomainException and ExceptionHandlingMiddleware writes the 400 ProblemDetails.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/collections")
        {
            Content = JsonContent.Create(new CreateCollectionRequest("ab", "1"))
        };
        AddTraceParent(request, traceId);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(traceId.ToString(), body.RootElement.GetProperty("traceId").GetString());
    }

    private static HttpRequestMessage LoginRequestWithTraceId(string email, string password, ActivityTraceId traceId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, password))
        };
        AddTraceParent(request, traceId);
        return request;
    }

    // W3C trace context header: version-traceId-parentSpanId-flags ("01" = sampled).
    // ASP.NET Core reads it and continues this trace instead of starting a new one.
    private static void AddTraceParent(HttpRequestMessage request, ActivityTraceId traceId) =>
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
}
