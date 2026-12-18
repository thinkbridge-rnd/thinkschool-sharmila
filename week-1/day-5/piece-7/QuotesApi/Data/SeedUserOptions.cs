namespace QuotesApi.Data;

/// <summary>
/// The "SeedUser" section of configuration: the one user DevUserSeeder creates.
/// Locally both values are kept in user-secrets (dotnet user-secrets set "SeedUser:Email" ...),
/// in Azure they are Container App secrets. Never in appsettings.json, because the password is a secret.
/// </summary>
public sealed record SeedUserOptions
{
    public const string SectionName = "SeedUser";

    public string? Email { get; init; }
    public string? Password { get; init; }

    /// <summary>
    /// Day 5 piece 7: outside Development the user is created ONLY when this is true.
    /// The deployed API has no sign-up endpoint, so without it nobody can log in there and
    /// the smoke test cannot reach login, refresh, logout or any write endpoint.
    /// It is false by default, so a deployment that does not set it never gets a seeded user.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>The password is a secret, so ToString() never prints it.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Email = {Email}, Password = ***, Enabled = {Enabled}");
        return true;
    }
}
