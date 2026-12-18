namespace QuotesApi.Auth;

/// <summary>
/// The "Jwt" section of configuration. Issuer, Audience, AccessTokenMinutes and RefreshTokenDays live in
/// appsettings.json. SigningKey is a secret, so it is NOT in appsettings.json: it comes from
/// user-secrets on a dev machine, or the Jwt__SigningKey environment variable on a server.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    // HS256 needs a key of at least 256 bits = 32 bytes.
    public const int MinKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;

    /// <summary>Base64 text of at least 32 random bytes.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>How long a refresh token can be used before the user must log in again.</summary>
    public int RefreshTokenDays { get; set; } = 7;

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
