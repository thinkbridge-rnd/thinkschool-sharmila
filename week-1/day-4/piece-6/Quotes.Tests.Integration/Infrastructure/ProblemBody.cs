namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// The JSON shape of a ProblemDetails response (RFC 7807), as the tests read it.
/// Errors is only filled for validation problems (Results.ValidationProblem):
/// field name -> messages, e.g. { "text": ["Quote text must be between 1 and 1000 characters."] }.
/// </summary>
public sealed record ProblemBody(
    string? Title,
    int? Status,
    string? Detail,
    Dictionary<string, string[]>? Errors);
