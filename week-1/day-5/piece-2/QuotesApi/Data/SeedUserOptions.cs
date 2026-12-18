namespace QuotesApi.Data;

/// <summary>
/// The "SeedUser" section of configuration: the one user DevUserSeeder creates in Development.
/// Both values are kept in user-secrets (dotnet user-secrets set "SeedUser:Email" ...),
/// never in appsettings.json, because the password is a secret.
/// </summary>
public sealed record SeedUserOptions
{
    public const string SectionName = "SeedUser";

    public string? Email { get; init; }
    public string? Password { get; init; }

    /// <summary>The password is a secret, so ToString() never prints it.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Email = {Email}, Password = ***");
        return true;
    }
}
