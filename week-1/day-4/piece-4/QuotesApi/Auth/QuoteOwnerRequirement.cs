using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Auth;

/// <summary>
/// The rule "you may only change a quote that you created".
/// A requirement only NAMES the rule; it has no logic. The logic is in QuoteOwnerHandler.
/// This rule cannot be checked from the token alone (the token does not know who created
/// quote 42), which is why it needs its own handler instead of RequireClaim.
/// </summary>
public sealed class QuoteOwnerRequirement : IAuthorizationRequirement;
