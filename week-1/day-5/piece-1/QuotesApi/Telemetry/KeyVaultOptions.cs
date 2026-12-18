namespace QuotesApi.Telemetry;

/// <summary>
/// The "KeyVault" section of configuration. VaultUri is only the vault's address, not a secret,
/// but it is set per environment (user-secrets on a dev machine, the KeyVault__VaultUri app
/// setting in Azure), so it is not in appsettings.json either.
/// Read in Program.cs BEFORE the app is built (Key Vault must be added as a configuration source
/// first), so it is bound with GetSection(...).Get&lt;KeyVaultOptions&gt;() instead of IOptions.
/// </summary>
public sealed record KeyVaultOptions
{
    public const string SectionName = "KeyVault";

    /// <summary>For example https://kv-quotes-sharmila.vault.azure.net/</summary>
    public string? VaultUri { get; init; }
}
