namespace QuotesApi.Telemetry;

/// <summary>
/// The "ApplicationInsights" section of configuration. ConnectionString is a secret:
/// it comes from the Key Vault secret "ApplicationInsights--ConnectionString", never from
/// appsettings.json. Like KeyVaultOptions, it is read in Program.cs before the app is built,
/// because UseAzureMonitor needs it while the services are being registered.
/// </summary>
public sealed record ApplicationInsightsOptions
{
    public const string SectionName = "ApplicationInsights";

    public string? ConnectionString { get; init; }

    /// <summary>The connection string is a secret, so ToString() never prints it.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("ConnectionString = ***");
        return true;
    }
}
