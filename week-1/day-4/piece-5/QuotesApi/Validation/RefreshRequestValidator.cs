using QuotesApi.Contracts;

namespace QuotesApi.Validation;

/// <summary>
/// Checks the body of POST /api/auth/refresh and POST /api/auth/logout:
/// both need a refresh_token. An empty dictionary means "no errors".
/// </summary>
public static class RefreshRequestValidator
{
    public static Dictionary<string, string[]> Validate(RefreshRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            errors["refresh_token"] = ["refresh_token is required."];

        return errors;
    }
}
