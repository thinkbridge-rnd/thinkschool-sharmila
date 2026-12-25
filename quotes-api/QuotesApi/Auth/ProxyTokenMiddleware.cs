using System.Diagnostics;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace QuotesApi.Auth;

/// <summary>
/// Refuses every /api call that does not carry the Managed Identity token of QuotesProxy.
/// Does nothing when ProxyAuth:Required is false.
///
/// One request can carry TWO tokens, which answer two different questions:
/// - X-Proxy-Token (checked here):    which APP is calling? It must be our proxy.
/// - Authorization (checked later):   which USER is calling? Needed only to create or delete.
/// The proxy's token never becomes context.User, so the proxy cannot create or delete anything
/// by itself.
///
/// - no token, or a bad / expired one           -> 401
/// - a valid token that belongs to another app  -> 403
/// </summary>
public sealed class ProxyTokenMiddleware
{
    /// <summary>The header QuotesProxy puts its token in, e.g. "X-Proxy-Token: eyJ...".</summary>
    public const string HeaderName = "X-Proxy-Token";

    /// <summary>The claim in an Entra v2 token that says which app asked for it.</summary>
    private const string CallerClaim = "azp";

    private readonly RequestDelegate _next;
    private readonly ProxyAuthOptions _options;
    private readonly ILogger<ProxyTokenMiddleware> _logger;

    public ProxyTokenMiddleware(
        RequestDelegate next, IOptions<ProxyAuthOptions> options, ILogger<ProxyTokenMiddleware> logger)
    {
        _next = next;
        _options = options.Value;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // /health stays open: Azure and the smoke test call it without a token.
        if (!_options.Required || !context.Request.Path.StartsWithSegments("/api"))
        {
            await _next(context);
            return;
        }

        // Checks the signature, tenant, audience and lifetime (see AuthExtensions).
        var result = await context.AuthenticateAsync(AuthSchemes.Proxy);
        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "Refused {Method} {Path}: no valid proxy token", context.Request.Method, context.Request.Path);
            await Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Proxy token required",
                detail: "Call this API through QuotesProxy.").ExecuteAsync(context);
            return;
        }

        var callerId = result.Principal.FindFirst(CallerClaim)?.Value;
        if (!string.Equals(callerId, _options.ClientId, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Refused a valid token of another app: {CallerClientId}", callerId);
            await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Caller not allowed",
                detail: "The token is valid, but it does not belong to QuotesProxy.").ExecuteAsync(context);
            return;
        }

        // Proof for the logs: which Managed Identity made this call. Never the token itself.
        Activity.Current?.SetTag("ProxyClientId", callerId);
        _logger.LogInformation("Accepted the managed identity token of proxy {ProxyClientId}", callerId);

        await _next(context);
    }
}
