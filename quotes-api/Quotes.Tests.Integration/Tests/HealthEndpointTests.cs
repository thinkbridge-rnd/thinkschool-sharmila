using System.Net;
using Quotes.Tests.Integration.Infrastructure;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// GET /health is what "docker run" + curl uses to check that the container runs the real app.
/// It must work without a token and must check the real SQL Server database.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class HealthEndpointTests : IntegrationTestBase
{
    public HealthEndpointTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task Health_WithoutToken_DatabaseReachable_Returns200Healthy()
    {
        // Act: Client is not signed in.
        var response = await Client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
