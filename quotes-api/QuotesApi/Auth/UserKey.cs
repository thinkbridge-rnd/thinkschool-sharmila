using System.Security.Claims;

namespace QuotesApi.Auth;

/// <summary>
/// Turns the signed-in user into ONE string that we store as a quote's owner and compare later.
///
/// We have two kinds of users, and each has its own kind of id:
/// - Entra users: the "oid" claim (object id), a GUID that is the same for this person in
///   every app of our tenant and never changes.
/// - Our own users: the "sub" claim, which TokenService sets to User.Id (1, 2, 3, ...).
/// The prefix keeps the two apart, so "local:1" and an Entra user can never be mixed up.
/// </summary>
public static class UserKey
{
    public const string EntraPrefix = "entra:";
    public const string LocalPrefix = "local:";

    /// <returns>"entra:{oid}", "local:{sub}", or null when the token has neither.</returns>
    public static string? From(ClaimsPrincipal user)
    {
        // Check "oid" first: Entra tokens also have a "sub", but Entra's "sub" is different for
        // every app, while "oid" is the stable id of the person.
        var oid = user.FindFirst("oid")?.Value;
        if (!string.IsNullOrWhiteSpace(oid))
            return EntraPrefix + oid;

        var sub = user.FindFirst("sub")?.Value;
        if (!string.IsNullOrWhiteSpace(sub))
            return LocalPrefix + sub;

        return null;
    }
}
