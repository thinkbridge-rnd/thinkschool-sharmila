namespace QuotesApi.Auth;

/// <summary>
/// Names of the authorization policies defined in Program.cs.
/// Endpoints ask for a policy BY NAME ("can they do this?"). Which claims or rules make up
/// that policy is decided in one place (Program.cs), so the endpoints never change when the rules do.
/// </summary>
public static class Policies
{
    /// <summary>Create quotes: the token must have the quotes.write scope.</summary>
    public const string CanEditQuotes = "can-edit-quotes";

    /// <summary>
    /// Delete a quote: the token must have the quotes.write scope AND the caller must be
    /// the user who created the quote (QuoteOwnerRequirement).
    /// </summary>
    public const string CanDeleteOwnQuotes = "can-delete-own-quotes";

    /// <summary>
    /// Create a collection, or add/remove a quote in one: the token must have the quotes.write scope.
    /// Collections are part of the Quotes API, so they use the same write permission.
    /// </summary>
    public const string CanEditCollections = "can-edit-collections";
}
