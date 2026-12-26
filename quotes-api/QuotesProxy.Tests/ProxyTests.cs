using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;

namespace QuotesProxy.Tests;

public class ProxyTests
{
    // ---------- The Managed Identity token ----------

    [Fact]
    public async Task Every_call_to_the_API_carries_the_managed_identity_token()
    {
        using var app = new ProxyTestApp();

        await app.CreateClient().GetAsync("/api/quotes");

        Assert.Equal(FakeCredential.Token, app.Api.HeaderOf(ApiForwarder.ProxyTokenHeader));
        // The token is asked for QuotesAPI, not for some other service.
        Assert.Equal($"api://{ProxyTestApp.ApiClientId}/.default", app.Credential.RequestedScope);
    }

    [Fact]
    public async Task A_proxy_token_sent_by_the_caller_is_replaced()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add(ApiForwarder.ProxyTokenHeader, "forged-token");

        await client.GetAsync("/api/quotes");

        Assert.Equal(FakeCredential.Token, app.Api.HeaderOf(ApiForwarder.ProxyTokenHeader));
    }

    [Fact]
    public async Task The_users_own_token_still_reaches_the_API()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "user-token");

        await client.GetAsync("/api/quotes");

        Assert.Equal("Bearer user-token", app.Api.HeaderOf("Authorization"));
        Assert.Equal(FakeCredential.Token, app.Api.HeaderOf(ApiForwarder.ProxyTokenHeader));
    }

    [Fact]
    public async Task Without_a_managed_identity_the_call_fails_and_never_reaches_the_API()
    {
        using var app = new ProxyTestApp(new FakeCredential { HasNoIdentity = true });

        var response = await app.CreateClient().GetAsync("/api/quotes");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Null(app.Api.Received);
    }

    // ---------- Requests and answers stay the same ----------

    [Fact]
    public async Task Path_and_query_are_forwarded_and_the_answer_comes_back()
    {
        using var app = new ProxyTestApp();
        app.Api.Answer = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"items":[]}""", Encoding.UTF8, "application/json")
        };

        var response = await app.CreateClient().GetAsync("/api/quotes?page=2&size=10");

        Assert.Equal("https://api.example.com/api/quotes?page=2&size=10", app.Api.Received!.RequestUri!.ToString());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("""{"items":[]}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_POST_body_is_forwarded_and_Location_comes_back()
    {
        using var app = new ProxyTestApp();
        app.Api.Answer = () =>
        {
            var created = new HttpResponseMessage(HttpStatusCode.Created);
            created.Headers.Location = new Uri("/api/quotes/7", UriKind.Relative);
            return created;
        };
        const string json = """{"author":"Ada","text":"Hello"}""";

        var response = await app.CreateClient().PostAsync(
            "/api/quotes", new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpMethod.Post, app.Api.Received!.Method);
        Assert.Equal(json, app.Api.ReceivedBody);
        Assert.Equal("application/json", app.Api.Received.Content!.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/quotes/7", response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task The_status_code_of_the_API_is_kept(HttpStatusCode status)
    {
        using var app = new ProxyTestApp();
        app.Api.Answer = () => new HttpResponseMessage(status);

        var response = await app.CreateClient().DeleteAsync("/api/quotes/1");

        Assert.Equal(status, response.StatusCode);
    }

    [Fact]
    public async Task An_API_that_cannot_be_reached_gives_502()
    {
        using var app = new ProxyTestApp();
        app.Api.Answer = () => throw new HttpRequestException("no connection");

        Assert.Equal(HttpStatusCode.BadGateway, (await app.CreateClient().GetAsync("/api/quotes")).StatusCode);
    }

    [Fact]
    public async Task An_API_that_does_not_answer_in_time_gives_504()
    {
        using var app = new ProxyTestApp();
        app.Api.Answer = () => throw new TaskCanceledException("timeout");

        Assert.Equal(HttpStatusCode.GatewayTimeout, (await app.CreateClient().GetAsync("/api/quotes")).StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/health2")]
    [InlineData("/apiquotes")]
    public async Task Only_addresses_under_api_are_forwarded(string url)
    {
        using var app = new ProxyTestApp();

        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().GetAsync(url)).StatusCode);
        Assert.Null(app.Api.Received);
    }

    [Fact]
    public async Task Health_answers_without_calling_the_API()
    {
        using var app = new ProxyTestApp();

        Assert.Equal("Healthy", await app.CreateClient().GetStringAsync("/health"));
        Assert.Null(app.Api.Received);
    }

    // ---------- Login limit ----------

    private static HttpRequestMessage LoginFrom(string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("""{"email":"a@b.c","password":"guess"}""", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        request.Headers.Add("Origin", ProxyTestApp.WebsiteOrigin);
        return request;
    }

    private static async Task UseAllAttemptsAsync(HttpClient client, string ip)
    {
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(LoginFrom(ip))).StatusCode);
    }

    [Fact]
    public async Task Too_many_logins_from_one_address_get_429_and_never_reach_the_API()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();
        await UseAllAttemptsAsync(client, "203.0.113.7");
        app.Api.Answer = () => throw new InvalidOperationException("The API must not be called.");

        var response = await client.SendAsync(LoginFrom("203.0.113.7"));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("60", response.Headers.RetryAfter!.ToString());
        Assert.Contains("Too many sign-in attempts", await response.Content.ReadAsStringAsync());
        // Without this header the website could not read the answer.
        Assert.True(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Another_visitor_can_still_sign_in()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();
        await UseAllAttemptsAsync(client, "203.0.113.7");

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(LoginFrom("203.0.113.8"))).StatusCode);
    }

    [Fact]
    public async Task An_invented_address_does_not_help()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();
        await UseAllAttemptsAsync(client, "203.0.113.7");

        // The visitor sent "1.2.3.4"; Azure added the real address after it.
        var response = await client.SendAsync(LoginFrom("1.2.3.4, 203.0.113.7"));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Reading_quotes_is_not_limited()
    {
        using var app = new ProxyTestApp();
        var client = app.CreateClient();

        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/quotes")).StatusCode);
    }

    // ---------- CORS ----------

    [Theory]
    [InlineData(ProxyTestApp.WebsiteOrigin, true)]
    [InlineData("https://evil.example.com", false)]
    public async Task Only_the_website_may_call_the_proxy_from_a_browser(string origin, bool allowed)
    {
        using var app = new ProxyTestApp();
        // The question a browser asks before POST /api/quotes.
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/quotes");
        preflight.Headers.Add("Origin", origin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        var response = await app.CreateClient().SendAsync(preflight);

        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        // The proxy answers this question itself.
        Assert.Null(app.Api.Received);
    }

    // ---------- Configuration ----------

    private static ProxyOptions ValidOptions() => new()
    {
        ApiBaseUrl = "https://api.example.com",
        ApiClientId = ProxyTestApp.ApiClientId,
        ManagedIdentityClientId = "bbbbbbbb-1111-2222-3333-444444444444"
    };

    [Fact]
    public void Correct_settings_are_valid() => Assert.True(ValidOptions().IsValid());

    [Theory]
    [InlineData("")]
    [InlineData("http://api.example.com")]   // not https: tokens would be readable
    public void A_wrong_API_address_is_not_valid(string url)
    {
        var options = ValidOptions();
        options.ApiBaseUrl = url;

        Assert.False(options.IsValid());
    }

    [Theory]
    [InlineData("not-a-guid", "bbbbbbbb-1111-2222-3333-444444444444")]
    [InlineData(ProxyTestApp.ApiClientId, "")]
    public void A_wrong_client_id_is_not_valid(string apiClientId, string identityClientId)
    {
        var options = ValidOptions();
        options.ApiClientId = apiClientId;
        options.ManagedIdentityClientId = identityClientId;

        Assert.False(options.IsValid());
    }

    [Fact]
    public void The_proxy_does_not_start_with_wrong_settings()
    {
        using var app = new ProxyTestApp(configure: builder => builder.UseSetting("Proxy:ApiBaseUrl", ""));

        // Any exception counts. The app stops while the test host is still waiting for it, so the
        // test sees OptionsValidationException or, on a busy computer, ObjectDisposedException.
        // Which settings are wrong is checked above, without starting the app.
        Assert.NotNull(Record.Exception(() => app.CreateClient()));
    }
}
