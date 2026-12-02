using System.Net;
using System.Net.Http.Json;
using Api;
using Api.Integrations.Withings;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Tests.Integration;

namespace Tests.Integrations.Withings;

public class WithingsApiTests : IDisposable
{
    private const string AppUrl = "https://app.example.test/";

    private readonly ApiTestFactory _baseFactory = new();
    private readonly IWithingsClient _withingsClient = Substitute.For<IWithingsClient>();

    public void Dispose() => _baseFactory.Dispose();

    /// <summary>The API with Withings configured, enabled for <paramref name="enabledUsers"/>, and a stubbed client.</summary>
    private WebApplicationFactory<Program> WithWithings(string enabledUsers) =>
        _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Withings:ClientId"] = "client-id",
                    ["Withings:ClientSecret"] = "client-secret",
                    ["Withings:RedirectUri"] = "https://api.example.test/api/withings/callback",
                    ["Withings:AppUrl"] = AppUrl,
                    ["Withings:EnabledUsers"] = enabledUsers,
                });
            });
            builder.ConfigureTestServices(services => services.AddSingleton(_withingsClient));
        });

    private static HttpClient Client(WebApplicationFactory<Program> factory, string? apiKey)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (apiKey != null)
        {
            client.DefaultRequestHeaders.Add("X-API-Key", apiKey);
        }
        return client;
    }

    /// <summary>Starts a connection as the given user and returns the state Withings would send back.</summary>
    private static async Task<string> StartConnecting(HttpClient client)
    {
        var connect = await client.GetFromJsonAsync<WithingsConnectResponse>("/api/withings/connect");
        return QueryHelpers.ParseQuery(new Uri(connect!.Url).Query)["state"].ToString();
    }

    private void WithingsAcceptsTheCode() =>
        _withingsClient.ExchangeCodeAsync("the-code", Arg.Any<CancellationToken>())
            .Returns(new WithingsTokens("111", "access", "refresh", DateTimeOffset.UtcNow.AddHours(3)));

    [Fact]
    public async Task Status_WhenNotConfigured_ReturnsNotFound()
    {
        var client = Client(_baseFactory, ApiTestFactory.AliceKey);

        var response = await client.GetAsync("/api/withings/status");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Status_ForAUserNotEnabled_ReturnsNotFound()
    {
        var client = Client(WithWithings("alice"), ApiTestFactory.BobKey);

        var response = await client.GetAsync("/api/withings/status");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Status_WithoutApiKey_ReturnsUnauthorized()
    {
        var client = Client(WithWithings("alice"), null);

        var response = await client.GetAsync("/api/withings/status");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Status_BeforeConnecting_IsNotConnected()
    {
        var client = Client(WithWithings("alice"), ApiTestFactory.AliceKey);

        var status = await client.GetFromJsonAsync<WithingsStatus>("/api/withings/status");

        status!.Connected.Should().BeFalse();
    }

    [Fact]
    public async Task Connect_ReturnsTheWithingsAuthorizeUrl()
    {
        var client = Client(WithWithings("alice"), ApiTestFactory.AliceKey);

        var connect = await client.GetFromJsonAsync<WithingsConnectResponse>("/api/withings/connect");

        using var _ = new AssertionScope();
        var url = new Uri(connect!.Url);
        url.GetLeftPart(UriPartial.Path).Should().Be(WithingsController.AuthorizeUrl);
        var query = QueryHelpers.ParseQuery(url.Query);
        query["response_type"].ToString().Should().Be("code");
        query["client_id"].ToString().Should().Be("client-id");
        query["scope"].ToString().Should().Be("user.metrics");
        query["redirect_uri"].ToString().Should().Be("https://api.example.test/api/withings/callback");
        query["state"].ToString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Callback_StoresTheTokensAndRedirectsToTheApp()
    {
        WithingsAcceptsTheCode();
        var factory = WithWithings("alice");
        var alice = Client(factory, ApiTestFactory.AliceKey);
        var state = await StartConnecting(alice);

        var callback = await Client(factory, null).GetAsync($"/api/withings/callback?code=the-code&state={state}");

        using var _ = new AssertionScope();
        callback.StatusCode.Should().Be(HttpStatusCode.Redirect);
        callback.Headers.Location!.ToString().Should().Be($"{AppUrl}?withings=connected");
        (await alice.GetFromJsonAsync<WithingsStatus>("/api/withings/status"))!.Connected.Should().BeTrue();
    }

    [Fact]
    public async Task Callback_ConnectsOnlyTheUserWhoStarted()
    {
        WithingsAcceptsTheCode();
        var factory = WithWithings("alice,bob");
        var state = await StartConnecting(Client(factory, ApiTestFactory.AliceKey));

        await Client(factory, null).GetAsync($"/api/withings/callback?code=the-code&state={state}");

        var bob = Client(factory, ApiTestFactory.BobKey);
        (await bob.GetFromJsonAsync<WithingsStatus>("/api/withings/status"))!.Connected.Should().BeFalse();
    }

    [Fact]
    public async Task Callback_WithAnUnknownState_ReturnsBadRequest()
    {
        var client = Client(WithWithings("alice"), null);

        var response = await client.GetAsync("/api/withings/callback?code=the-code&state=made-up");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Callback_UsedTwice_IsRejectedTheSecondTime()
    {
        WithingsAcceptsTheCode();
        var factory = WithWithings("alice");
        var state = await StartConnecting(Client(factory, ApiTestFactory.AliceKey));
        var browser = Client(factory, null);
        await browser.GetAsync($"/api/withings/callback?code=the-code&state={state}");

        var second = await browser.GetAsync($"/api/withings/callback?code=the-code&state={state}");

        second.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Callback_WhenTheUserDeclines_RedirectsAsCancelled()
    {
        var factory = WithWithings("alice");
        var alice = Client(factory, ApiTestFactory.AliceKey);
        var state = await StartConnecting(alice);

        var callback = await Client(factory, null).GetAsync($"/api/withings/callback?error=access_denied&state={state}");

        using var _ = new AssertionScope();
        callback.Headers.Location!.ToString().Should().Be($"{AppUrl}?withings=cancelled");
        (await alice.GetFromJsonAsync<WithingsStatus>("/api/withings/status"))!.Connected.Should().BeFalse();
    }

    [Fact]
    public async Task Callback_WhenTheExchangeFails_RedirectsAsFailed()
    {
        _withingsClient.ExchangeCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new WithingsException("nope"));
        var factory = WithWithings("alice");
        var alice = Client(factory, ApiTestFactory.AliceKey);
        var state = await StartConnecting(alice);

        var callback = await Client(factory, null).GetAsync($"/api/withings/callback?code=the-code&state={state}");

        using var _ = new AssertionScope();
        callback.Headers.Location!.ToString().Should().Be($"{AppUrl}?withings=failed");
        (await alice.GetFromJsonAsync<WithingsStatus>("/api/withings/status"))!.Connected.Should().BeFalse();
    }
}
