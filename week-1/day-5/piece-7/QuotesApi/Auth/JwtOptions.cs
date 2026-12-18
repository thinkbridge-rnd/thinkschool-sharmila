namespace QuotesApi.Auth;

/// <summary>
/// The "Jwt" section of configuration, bound once in AddJwtAuthentication and injected as
/// IOptions / IOptionsSnapshot / IOptionsMonitor&lt;JwtOptions&gt;.
/// Issuer, Audience, AccessTokenLifetime and RefreshTokenLifetime live in appsettings.json
/// (and can be overridden by appsettings.{Environment}.json and environment variables).
/// SigningKey is a secret, so it is NOT in appsettings.json: it comes from user-secrets on a
/// dev machine, or the Jwt__SigningKey environment variable (a Key Vault reference) in Azure.
/// A record with init-only properties: the values are set once by the configuration binder
/// and cannot be changed by the code that receives them.
/// </summary>
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    // HS256 needs a key of at least 256 bits = 32 bytes.
    public const int MinKeyBytes = 32;

    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;

    /// <summary>Base64 text of at least 32 random bytes.</summary>
    public string SigningKey { get; init; } = string.Empty;

    /// <summary>
    /// How long an access token is valid. In JSON a TimeSpan is written as "hh:mm:ss",
    /// e.g. "00:15:00" for 15 minutes.
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long a refresh token can be used before the user must log in again.
    /// In JSON: "d.hh:mm:ss", e.g. "7.00:00:00" for 7 days.
    /// </summary>
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// A record's generated ToString() prints every property, which would include the signing key.
    /// This replaces the property list so that logging a JwtOptions never writes the secret.
    /// </summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Issuer = {Issuer}, Audience = {Audience}, ");
        builder.Append($"AccessTokenLifetime = {AccessTokenLifetime}, RefreshTokenLifetime = {RefreshTokenLifetime}, ");
        builder.Append("SigningKey = ***");
        return true;
    }

    /// <summary>Returns the raw key bytes, or null when the key is missing, not Base64, or too short.</summary>
    public byte[]? TryGetKeyBytes()
    {
        if (string.IsNullOrWhiteSpace(SigningKey))
            return null;

        try
        {
            var bytes = Convert.FromBase64String(SigningKey);
            return bytes.Length >= MinKeyBytes ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
