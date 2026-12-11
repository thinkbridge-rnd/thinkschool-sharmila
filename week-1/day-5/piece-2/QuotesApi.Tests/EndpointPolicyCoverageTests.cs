using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 piece 3 rule: "policies on every mutating endpoint".
/// Instead of trusting that we remembered every endpoint by hand, this test asks the app
/// for ALL its endpoints and checks every POST/PUT/PATCH/DELETE. If someone adds a new
/// mutating endpoint later and forgets .RequireAuthorization(...), this test fails.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class EndpointPolicyCoverageTests
{
    private readonly SqlServerFixture _sqlServer;

    public EndpointPolicyCoverageTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly string[] MutatingMethods = ["POST", "PUT", "PATCH", "DELETE"];

    /// <summary>
    /// The only mutating endpoints that are allowed to have no policy. They must stay open,
    /// because they are how a caller GETS a token in the first place.
    /// </summary>
    private static readonly HashSet<string> OpenOnPurpose =
    [
        "POST /api/auth/login",
        "POST /api/auth/refresh",
        "POST /api/auth/logout",
    ];

    private static List<(string Name, RouteEndpoint Endpoint)> MutatingEndpoints(AuthTestApp app)
    {
        var endpoints = app.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        return endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
                .Where(m => MutatingMethods.Contains(m))
                // "/api/quotes/" and "/api/quotes" are the same route, so drop a trailing "/".
                .Select(m => ($"{m} {(e.RoutePattern.RawText ?? string.Empty).TrimEnd('/')}", e)))
            .ToList();
    }

    [Fact]
    public async Task Every_mutating_endpoint_has_a_named_policy_except_the_auth_endpoints()
    {
        await using var app = new AuthTestApp(_sqlServer);

        var missingPolicy = MutatingEndpoints(app)
            .Where(x => !OpenOnPurpose.Contains(x.Name))
            .Where(x => !x.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Any(a => !string.IsNullOrEmpty(a.Policy)))
            .Select(x => x.Name)
            .ToList();

        // Empty list = every mutating endpoint asks for a policy by name.
        Assert.Empty(missingPolicy);
    }

    [Fact]
    public async Task The_endpoints_we_expect_are_really_protected()
    {
        await using var app = new AuthTestApp(_sqlServer);
        var protectedNames = MutatingEndpoints(app)
            .Where(x => x.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any())
            .Select(x => x.Name)
            .ToHashSet();

        // A safety check for the test above: if endpoint discovery found nothing,
        // "no endpoint is missing a policy" would pass for the wrong reason.
        Assert.Contains("POST /api/quotes", protectedNames);
        Assert.Contains("DELETE /api/quotes/{id:int}", protectedNames);
        Assert.Contains("POST /api/collections", protectedNames);
        Assert.Contains("POST /api/collections/{id:int}/quotes/{quoteId:int}", protectedNames);
        Assert.Contains("DELETE /api/collections/{id:int}/quotes/{quoteId:int}", protectedNames);
    }
}
