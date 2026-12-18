using Azure.Identity;

namespace QuotesApi.Telemetry;

/// <summary>
/// Production telemetry: logs, metrics and traces go to Azure Application Insights.
///
/// Where the App Insights connection string comes from:
/// 1. "KeyVault:VaultUri" points at our Azure Key Vault. It is NOT a secret, only an address,
///    so it is set in user-secrets (local) or as an app setting (Azure), never in appsettings.json.
/// 2. The vault holds the secret "ApplicationInsights--ConnectionString". The Key Vault
///    configuration provider turns "--" into ":", so the app reads it as
///    "ApplicationInsights:ConnectionString", like any other setting.
/// The connection string itself is never written in the code or in a settings file.
///
/// When neither is set (tests, CI, a fresh clone) the app runs exactly as before:
/// traces go only to the local OTLP dashboard. UseAzureMonitor would throw without a
/// connection string, so it is only turned on when one was found.
/// </summary>
public static class AzureMonitorSetup
{
    public const string KeyVaultUriKey = "KeyVault:VaultUri";
    public const string ConnectionStringKey = "ApplicationInsights:ConnectionString";

    // Secret name in Key Vault. Key Vault names allow only letters, digits and "-",
    // so "--" stands for the ":" in the configuration key above.
    public const string ConnectionStringSecretName = "ApplicationInsights--ConnectionString";

    /// <returns>The vault address, or null when no vault is configured.</returns>
    /// <exception cref="InvalidOperationException">The value is set but is not an https URL.</exception>
    public static Uri? GetKeyVaultUri(IConfiguration configuration)
    {
        // Typed read of the "KeyVault" section (null when the section does not exist).
        var value = configuration.GetSection(KeyVaultOptions.SectionName).Get<KeyVaultOptions>()?.VaultUri;
        if (string.IsNullOrWhiteSpace(value))
            return null;

        // Fail at startup with a clear message instead of a confusing Azure SDK error later.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException(
                $"{KeyVaultUriKey} must be an https URL like https://my-vault.vault.azure.net/, but was '{value}'.");

        return uri;
    }

    /// <returns>The App Insights connection string, or null when telemetry to Azure is off.</returns>
    public static string? GetConnectionString(IConfiguration configuration)
    {
        // Typed read of the "ApplicationInsights" section (null when the section does not exist).
        var value = configuration.GetSection(ApplicationInsightsOptions.SectionName)
            .Get<ApplicationInsightsOptions>()?.ConnectionString;
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>
    /// Adds Key Vault as a configuration source when KeyVault:VaultUri is set.
    /// DefaultAzureCredential signs in as:
    /// - on your machine: the account you used for "az login" (or Visual Studio),
    /// - in Azure: the app's managed identity.
    /// That identity needs the "Key Vault Secrets User" role on the vault.
    /// </summary>
    public static void AddKeyVaultIfConfigured(this IConfigurationBuilder configuration, IConfiguration current)
    {
        var vaultUri = GetKeyVaultUri(current);
        if (vaultUri is null)
            return;

        configuration.AddAzureKeyVault(vaultUri, new DefaultAzureCredential());
    }
}
