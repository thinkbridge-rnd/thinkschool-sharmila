using FluentAssertions;
using Microsoft.Extensions.Configuration;
using QuotesApi.Telemetry;

namespace Quotes.Tests.Unit.Telemetry;

/// <summary>
/// Unit tests for AzureMonitorSetup: when is App Insights / Key Vault turned on,
/// and does a wrong vault address fail at startup with a clear message.
/// No Azure call is made here: an unset vault never builds a Key Vault client.
/// </summary>
public class AzureMonitorSetupTests
{
    private static IConfiguration ConfigWith(string key, string? value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })
            .Build();

    private static IConfiguration EmptyConfig() => new ConfigurationBuilder().Build();

    [Fact]
    public void GetConnectionString_NotSet_ReturnsNull()
    {
        AzureMonitorSetup.GetConnectionString(EmptyConfig()).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetConnectionString_Blank_ReturnsNull(string value)
    {
        var config = ConfigWith(AzureMonitorSetup.ConnectionStringKey, value);

        AzureMonitorSetup.GetConnectionString(config).Should().BeNull();
    }

    [Fact]
    public void GetConnectionString_Set_ReturnsIt()
    {
        // A fake value in the real format; not a working connection string.
        const string value = "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://example.invalid/";
        var config = ConfigWith(AzureMonitorSetup.ConnectionStringKey, value);

        AzureMonitorSetup.GetConnectionString(config).Should().Be(value);
    }

    [Fact]
    public void GetConnectionString_OnlyEnvironmentVariableSet_ReturnsIt()
    {
        // Day 5 piece 5: the Container App passes APPLICATIONINSIGHTS_CONNECTION_STRING.
        const string value = "InstrumentationKey=11111111-1111-1111-1111-111111111111;IngestionEndpoint=https://example.invalid/";
        var config = ConfigWith(AzureMonitorSetup.ConnectionStringEnvironmentVariable, value);

        AzureMonitorSetup.GetConnectionString(config).Should().Be(value);
    }

    [Fact]
    public void GetConnectionString_BothSet_SectionValueWins()
    {
        const string fromSection = "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://example.invalid/";
        const string fromEnvironment = "InstrumentationKey=11111111-1111-1111-1111-111111111111;IngestionEndpoint=https://example.invalid/";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AzureMonitorSetup.ConnectionStringKey] = fromSection,
                [AzureMonitorSetup.ConnectionStringEnvironmentVariable] = fromEnvironment,
            })
            .Build();

        AzureMonitorSetup.GetConnectionString(config).Should().Be(fromSection);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetConnectionString_EnvironmentVariableBlank_ReturnsNull(string value)
    {
        var config = ConfigWith(AzureMonitorSetup.ConnectionStringEnvironmentVariable, value);

        AzureMonitorSetup.GetConnectionString(config).Should().BeNull();
    }

    [Fact]
    public void GetKeyVaultUri_NotSet_ReturnsNull()
    {
        AzureMonitorSetup.GetKeyVaultUri(EmptyConfig()).Should().BeNull();
    }

    [Fact]
    public void GetKeyVaultUri_HttpsUrl_ReturnsUri()
    {
        var config = ConfigWith(AzureMonitorSetup.KeyVaultUriKey, "https://kv-quotes.vault.azure.net/");

        AzureMonitorSetup.GetKeyVaultUri(config).Should().Be(new Uri("https://kv-quotes.vault.azure.net/"));
    }

    [Theory]
    [InlineData("kv-quotes")]                          // only the name, not a URL
    [InlineData("http://kv-quotes.vault.azure.net/")]  // not https
    public void GetKeyVaultUri_NotAnHttpsUrl_Throws(string value)
    {
        var config = ConfigWith(AzureMonitorSetup.KeyVaultUriKey, value);

        var act = () => AzureMonitorSetup.GetKeyVaultUri(config);

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{AzureMonitorSetup.KeyVaultUriKey}*");
    }

    [Fact]
    public void AddKeyVaultIfConfigured_NoVault_AddsNoSource()
    {
        var builder = new ConfigurationBuilder();

        builder.AddKeyVaultIfConfigured(EmptyConfig());

        builder.Sources.Should().BeEmpty();
    }

    [Fact]
    public void AddKeyVaultIfConfigured_VaultSet_AddsOneSource()
    {
        var builder = new ConfigurationBuilder();
        var current = ConfigWith(AzureMonitorSetup.KeyVaultUriKey, "https://kv-quotes.vault.azure.net/");

        // Only registers the source. Secrets are loaded when Build() is called, which this test never does.
        builder.AddKeyVaultIfConfigured(current);

        builder.Sources.Should().ContainSingle();
    }

    [Fact]
    public void SecretName_MapsToTheConnectionStringKey()
    {
        // Key Vault's configuration provider replaces "--" with ":".
        AzureMonitorSetup.ConnectionStringSecretName.Replace("--", ":")
            .Should().Be(AzureMonitorSetup.ConnectionStringKey);
    }
}
