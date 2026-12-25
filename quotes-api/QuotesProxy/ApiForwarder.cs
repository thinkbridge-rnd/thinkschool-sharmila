using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;

namespace QuotesProxy;

/// <summary>
/// Sends one request on to QuotesAPI with the token of this app's Managed Identity, and copies
/// the answer back. The request itself is not changed.
/// </summary>
public sealed class ApiForwarder
{
    public const string HttpClientName = "quotes-api";

    /// <summary>The header QuotesAPI reads the proxy's token from (ProxyTokenMiddleware).</summary>
    public const string ProxyTokenHeader = "X-Proxy-Token";

    // Only these headers are copied. A list of what IS allowed is safer than a list of what is not:
    // an X-Proxy-Token sent by a browser, for example, never reaches the API.
    // Authorization is the signed-in USER's token; the API needs it to create a quote.
    private static readonly string[] RequestHeaders = ["Authorization", "Accept"];
    private static readonly string[] ResponseHeaders = ["Location", "WWW-Authenticate", "Cache-Control", "Retry-After"];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TokenCredential _credential;
    private readonly ProxyOptions _options;
    private readonly ILogger<ApiForwarder> _logger;

    public ApiForwarder(
        IHttpClientFactory httpClientFactory,
        TokenCredential credential,
        IOptions<ProxyOptions> options,
        ILogger<ApiForwarder> logger)
    {
        _httpClientFactory = httpClientFactory;
        _credential = credential;
        _options = options.Value;
        _logger = logger;
    }

    public async Task ForwardAsync(HttpContext context)
    {
        var ct = context.RequestAborted;

        AccessToken token;
        try
        {
            // Azure gives the token to this app because it knows the app, not because of a password.
            // The credential keeps the token in memory and asks for a new one before it expires.
            token = await _credential.GetTokenAsync(new TokenRequestContext([_options.ApiScope]), ct);
        }
        catch (AuthenticationFailedException ex)
        {
            // There is no fallback to a client secret on purpose: without its identity, the proxy fails.
            _logger.LogError(ex, "Could not get a managed identity token");
            await WriteProblemAsync(context, StatusCodes.Status502BadGateway,
                "The website could not sign in to the Quotes API.");
            return;
        }

        using var request = CreateRequest(context.Request);
        request.Headers.TryAddWithoutValidation(ProxyTokenHeader, token.Token);

        HttpResponseMessage response;
        try
        {
            response = await _httpClientFactory.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Could not reach the Quotes API");
            await WriteProblemAsync(context, StatusCodes.Status502BadGateway, "The Quotes API cannot be reached.");
            return;
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Our own timeout, not a user who closed the page.
            _logger.LogError(ex, "The Quotes API did not answer in time");
            await WriteProblemAsync(context, StatusCodes.Status504GatewayTimeout, "The Quotes API did not answer in time.");
            return;
        }

        using (response)
        {
            await CopyResponseAsync(response, context.Response, ct);
        }
    }

    private static HttpRequestMessage CreateRequest(HttpRequest source)
    {
        // Relative to HttpClient.BaseAddress, so a caller can never choose another server.
        var pathAndQuery = source.Path.ToUriComponent() + source.QueryString.ToUriComponent();
        var request = new HttpRequestMessage(
            new HttpMethod(source.Method), new Uri(pathAndQuery, UriKind.Relative));

        foreach (var name in RequestHeaders)
        {
            if (source.Headers.TryGetValue(name, out var values))
                request.Headers.TryAddWithoutValidation(name, values.ToArray());
        }

        // POST /api/quotes and POST /api/auth/login have a JSON body.
        if (source.ContentLength > 0 || source.Headers.ContainsKey("Transfer-Encoding"))
        {
            request.Content = new StreamContent(source.Body);
            request.Content.Headers.ContentLength = source.ContentLength;
            if (source.ContentType is not null)
                request.Content.Headers.TryAddWithoutValidation("Content-Type", source.ContentType);
        }

        return request;
    }

    private static async Task CopyResponseAsync(
        HttpResponseMessage source, HttpResponse target, CancellationToken ct)
    {
        // The status stays the same: a 400, 401 or 404 of the API must reach the website.
        target.StatusCode = (int)source.StatusCode;

        foreach (var name in ResponseHeaders)
        {
            if (source.Headers.TryGetValues(name, out var values))
                target.Headers[name] = values.ToArray();
        }

        target.ContentType = source.Content.Headers.ContentType?.ToString();
        target.ContentLength = source.Content.Headers.ContentLength;

        // 204 No Content must not have a body.
        if (target.StatusCode != StatusCodes.Status204NoContent)
            await source.Content.CopyToAsync(target.Body, ct);
    }

    private static Task WriteProblemAsync(HttpContext context, int status, string title) =>
        Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
}
