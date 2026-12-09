using System.Text.Json.Serialization;

namespace QuotesApi.Contracts;

public sealed record LoginRequest(string? Email, string? Password);

// snake_case names, as the task asks: {access_token, refresh_token, expires_in}.
// This is also the standard OAuth 2.0 token response shape (RFC 6749 section 5.1).
public sealed record LoginResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);
