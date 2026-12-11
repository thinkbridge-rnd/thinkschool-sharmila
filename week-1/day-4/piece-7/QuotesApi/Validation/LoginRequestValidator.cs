using QuotesApi.Contracts;

namespace QuotesApi.Validation;

/// <summary>
/// Checks the body of POST /api/auth/login before any database or BCrypt work is done.
/// An empty dictionary means "no errors".
/// </summary>
public static class LoginRequestValidator
{
    public static Dictionary<string, string[]> Validate(LoginRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Email))
            errors["email"] = ["Email is required."];

        // IsNullOrEmpty, not IsNullOrWhiteSpace: a password made of spaces is still a password.
        // Whether it is the RIGHT password is for BCrypt to decide, not this validator.
        if (string.IsNullOrEmpty(request.Password))
            errors["password"] = ["Password is required."];

        return errors;
    }
}
