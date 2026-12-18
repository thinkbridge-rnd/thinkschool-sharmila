using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Models;

namespace QuotesApi.Middleware;

public class ExceptionHandlingMiddleware
{
    // Not an official HTTP status code. It comes from nginx and means
    // "the client closed the connection before the server answered".
    public const int StatusClientClosedRequest = 499;

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    // InvokeAsync cannot take a CancellationToken parameter: ASP.NET decides this method's
    // shape. The request's token is context.RequestAborted, and we pass that on below.
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away. Not a server error, and nobody is left to read a body,
            // so we only set the status code: logs and metrics then show 499 instead of 200/500.
            // The "when" filter matters: if something was cancelled but the client is still
            // here (e.g. a timeout we set ourselves), it falls through to the 500 handler below.
            _logger.LogInformation(
                "Request {Method} {Path} was cancelled by the client",
                context.Request.Method, context.Request.Path);

            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusClientClosedRequest;
        }
        catch (BadHttpRequestException ex)
        {
            // Malformed JSON, or a query value that is not a number (e.g. ?page=abc).
            _logger.LogWarning(ex,
                "Bad request {Method} {Path}", context.Request.Method, context.Request.Path);

            await WriteProblemAsync(context, ex.StatusCode,
                "Invalid request", "The request could not be read. Check the JSON body and query values.",
                context.RequestAborted);
        }
        catch (DomainException ex)
        {
            // An aggregate refused the change because a business rule (invariant) would break,
            // e.g. adding the same quote to a collection twice. That is the client's mistake: 400.
            _logger.LogWarning(
                "Domain rule violated on {Method} {Path}: {Reason}",
                context.Request.Method, context.Request.Path, ex.Message);

            await WriteProblemAsync(context, StatusCodes.Status400BadRequest,
                "A business rule was violated.", ex.Message, context.RequestAborted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);

            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError,
                "An unexpected error occurred.", "Please try again later.", context.RequestAborted);
        }
    }

    private async Task WriteProblemAsync(
        HttpContext context, int statusCode, string title, string detail, CancellationToken ct)
    {
        if (context.Response.HasStarted)
        {
            // Headers are already sent; we cannot change the status code any more.
            _logger.LogWarning("Response already started; cannot write ProblemDetails");
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };
        // The same TraceId as in the logs and in Jaeger / Aspire, so a client can report it
        // and we can find the matching logs and trace.
        problem.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

        // Pass the content type explicitly: WriteAsJsonAsync would otherwise overwrite it
        // with "application/json" and clients would not recognise the body as ProblemDetails.
        // Writing the body is I/O too, so it gets the request's token like everything else.
        await context.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", cancellationToken: ct);
    }
}
