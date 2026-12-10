using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Models;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Base class for every integration test class.
///
/// xUnit creates a NEW instance of the test class for EVERY test method, and calls
/// InitializeAsync before the test and DisposeAsync after it. So for every single test:
///   - a new QuotesApiFactory starts the app with a brand-new in-memory database,
///   - a new HttpClient is created for that app,
///   - after the test, both are disposed and the database disappears.
/// No test can see data from another test, and the tests can run in any order.
/// </summary>
public abstract class IntegrationTestBase : IAsyncLifetime
{
    // Test-only password for users that exist only in the in-memory test database.
    protected const string Password = "correct horse battery staple";
    protected const string OwnerEmail = "owner@example.com";
    protected const string OtherUserEmail = "other@example.com";

    protected QuotesApiFactory Factory { get; private set; } = null!;

    /// <summary>This test's own client. Not signed in until a test calls SignInAsync.</summary>
    protected HttpClient Client { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new QuotesApiFactory();
        // CreateClient starts the app. Program.cs then applies the EF Core migrations
        // to the empty in-memory database, exactly like on a real first run.
        Client = Factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
    }

    /// <summary>
    /// Adds a user straight into this test's database. There is no sign-up endpoint,
    /// so this is the only way to get a user who can log in.
    /// </summary>
    protected async Task SeedUserAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(User.Create(email, Passwords.Hash(Password)));
        await db.SaveChangesAsync();
    }

    /// <summary>Logs in through the REAL endpoint and returns the token response.</summary>
    protected static async Task<LoginResponse> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        response.StatusCode.Should().Be(HttpStatusCode.OK, "the seeded user must be able to log in");
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    /// <summary>
    /// Seeds a user, logs in with the real login endpoint, and puts the access token on the
    /// client, so every later request from this client sends "Authorization: Bearer ...".
    /// The token is a real one: signed by the app's own TokenService and checked by the real JWT handler.
    /// </summary>
    protected async Task SignInAsync(HttpClient client, string email)
    {
        await SeedUserAsync(email);
        var login = await LoginAsync(client, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    /// <summary>Creates a quote through the real POST endpoint (the client must be signed in).</summary>
    protected static async Task<QuoteResponse> CreateQuoteAsync(
        HttpClient client,
        string author = "Seneca",
        string text = "Luck is what happens when preparation meets opportunity.")
    {
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest(author, text));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!;
    }

    /// <summary>Creates a collection through the real POST endpoint (the client must be signed in).</summary>
    protected static async Task<CollectionResponse> CreateCollectionAsync(
        HttpClient client, string name = "Morning motivation")
    {
        var response = await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest(name, "sharmila"));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CollectionResponse>())!;
    }

    /// <summary>
    /// Checks that the response really is ProblemDetails (the content type says so)
    /// and returns its body.
    /// </summary>
    protected static async Task<ProblemBody> ReadProblemAsync(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType.Should().NotBeNull();
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        return (await response.Content.ReadFromJsonAsync<ProblemBody>())!;
    }
}
