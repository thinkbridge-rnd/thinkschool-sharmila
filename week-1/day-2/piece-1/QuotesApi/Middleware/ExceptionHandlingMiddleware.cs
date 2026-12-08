using Microsoft.AspNetCore.Mvc;
using QuotesApi.Models;

namespace QuotesApi.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away. Not a server error, and nobody is left to read a response.
            _logger.LogInformation(
                "Request {Method} {Path} was cancelled by the client",
                context.Request.Method, context.Request.Path);
        }
        catch (BadHttpRequestException ex)
        {
            // Malformed JSON, or a query value that is not a number (e.g. ?page=abc).
            _logger.LogWarning(ex,
                "Bad request {Method} {Path}", context.Request.Method, context.Request.Path);

            await WriteProblemAsync(context, ex.StatusCode,
                "Invalid request", "The request could not be read. Check the JSON body and query values.");
        }
        catch (DomainException ex)
        {
            // An aggregate refused the change because a business rule (invariant) would break,
            // e.g. adding the same quote to a collection twice. That is the client's mistake: 400.
            _logger.LogWarning(
                "Domain rule violated on {Method} {Path}: {Reason}",
                context.Request.Method, context.Request.Path, ex.Message);

            await WriteProblemAsync(context, StatusCodes.Status400BadRequest,
                "A business rule was violated.", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);

            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError,
                "An unexpected error occurred.", "Please try again later.");
        }
    }

    private async Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail)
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
        problem.Extensions["traceId"] = context.TraceIdentifier;

        // Pass the content type explicitly: WriteAsJsonAsync would otherwise overwrite it
        // with "application/json" and clients would not recognise the body as ProblemDetails.
        await context.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json");
    }
}
