using System.Net;
using System.Net.Http.Json;
using Api;
using Api.DataAccess;
using Api.Filters;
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
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
    private readonly FixedTimeProvider _time = new(Now);

    public void Dispose() => _baseFactory.Dispose();

    /// <summary>
    /// The API with Withings configured, a stubbed client, and Withings turned on (as an admin
    /// would) for the comma-separated <paramref name="enabledUsers"/>.
    /// </summary>
    private WebApplicationFactory<Program> WithWithings(string enabledUsers)
    {
        var factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Withings:ClientId"] = "client-id",
                    ["Withings:ClientSecret"] = "client-secret",
                    ["Withings:RedirectUri"] = "https://api.example.test/api/withings/callback",
                    ["Withings:AppUrl"] = AppUrl,
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(_withingsClient);
                services.AddSingleton<TimeProvider>(_time);
            });
        });

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserRepository>();
        foreach (var userId in enabledUsers.Split(','))
        {
            users.EnsureExistsAsync(userId, ApiKeyAuthFilter.SeededHeightInCm).GetAwaiter().GetResult();
            var user = users.GetByIdAsync(userId).GetAwaiter().GetResult()!;
            user.WithingsEnabled = true;
            users.UpdateAsync(user).GetAwaiter().GetResult();
        }
        return factory;
    }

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

    /// <summary>Connects the API key's user through the real connect/callback flow, ending with <paramref name="tokens"/> stored.</summary>
    private async Task Connect(WebApplicationFactory<Program> factory, string apiKey, WithingsTokens tokens)
    {
        var code = $"code-{Guid.NewGuid():N}";
        _withingsClient.ExchangeCodeAsync(code, Arg.Any<CancellationToken>()).Returns(tokens);
        var state = await StartConnecting(Client(factory, apiKey));
        await Client(factory, null).GetAsync($"/api/withings/callback?code={code}&state={state}");
    }

    private static WithingsTokens Tokens(string name, DateTimeOffset expiresAt) =>
        new($"withings-{name}", $"access-{name}", $"refresh-{name}", expiresAt);

    private static WithingsReading Reading(int hoursAgo, decimal weightKg) =>
        new(Now.AddHours(-hoursAgo), weightKg, 11.2m, 3.1m);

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
    public async Task Status_AfterAnAdminTurnsWithingsOnForAUser_IsFound()
    {
        // alice is the admin (Admin:InitialUser) and has Withings; bob doesn't yet.
        var factory = WithWithings("alice");
        var bob = Client(factory, ApiTestFactory.BobKey);
        (await bob.GetAsync("/api/withings/status")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var put = await Client(factory, ApiTestFactory.AliceKey).PutAsJsonAsync(
            $"/api/users/{ApiTestFactory.BobUserId}",
            new Api.Controllers.UpdateUserRequest(ApiKeyAuthFilter.SeededHeightInCm, false, true));

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bob.GetAsync("/api/withings/status")).StatusCode.Should().Be(HttpStatusCode.OK);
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

    [Fact]
    public async Task Latest_WhenNotConnected_ReturnsConflict()
    {
        var client = Client(WithWithings("alice"), ApiTestFactory.AliceKey);

        var response = await client.GetAsync("/api/withings/latest");

        using var _ = new AssertionScope();
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<WithingsConflict>())!.Reason.Should().Be("not-connected");
    }

    [Fact]
    public async Task Latest_ForAUserNotEnabled_ReturnsNotFound()
    {
        var client = Client(WithWithings("alice"), ApiTestFactory.BobKey);

        var response = await client.GetAsync("/api/withings/latest");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Latest_ReturnsTheMostRecentReadingFromTheLast48Hours()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("a", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync("access-a", Now.AddHours(-48), Now, Arg.Any<CancellationToken>())
            .Returns([Reading(26, 69.9m), Reading(2, 69.25m)]);

        var reading = await Client(factory, ApiTestFactory.AliceKey).GetFromJsonAsync<WithingsReading>("/api/withings/latest");

        reading.Should().Be(Reading(2, 69.25m));
    }

    [Fact]
    public async Task Latest_WithNoReadings_ReturnsNoContent()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("a", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<WithingsReading>());

        var response = await Client(factory, ApiTestFactory.AliceKey).GetAsync("/api/withings/latest");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Latest_WhenTheAccessTokenHasExpired_RefreshesAndKeepsTheNewTokens()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("old", Now.AddSeconds(30)));
        _withingsClient.RefreshAsync("refresh-old", Arg.Any<CancellationToken>()).Returns(Tokens("new", Now.AddHours(3)));
        _withingsClient.GetReadingsAsync("access-new", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(1, 69.25m)]);
        var alice = Client(factory, ApiTestFactory.AliceKey);

        var first = await alice.GetAsync("/api/withings/latest");
        var second = await alice.GetAsync("/api/withings/latest");

        using var _ = new AssertionScope();
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        // The second call used the saved new tokens, so there was only one refresh.
        await _withingsClient.Received(1).RefreshAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Latest_WhenWithingsRejectsTheAccessToken_RefreshesAndRetries()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("old", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync("access-old", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Throws(new WithingsAuthException("revoked"));
        _withingsClient.RefreshAsync("refresh-old", Arg.Any<CancellationToken>()).Returns(Tokens("new", Now.AddHours(3)));
        _withingsClient.GetReadingsAsync("access-new", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(1, 69.25m)]);

        var reading = await Client(factory, ApiTestFactory.AliceKey).GetFromJsonAsync<WithingsReading>("/api/withings/latest");

        reading.Should().Be(Reading(1, 69.25m));
    }

    [Fact]
    public async Task Latest_WhenTheRefreshIsRefused_AsksToReconnect()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("old", Now.AddSeconds(30)));
        _withingsClient.RefreshAsync("refresh-old", Arg.Any<CancellationToken>()).Throws(new WithingsAuthException("refused"));

        var response = await Client(factory, ApiTestFactory.AliceKey).GetAsync("/api/withings/latest");

        using var _ = new AssertionScope();
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<WithingsConflict>())!.Reason.Should().Be("reconnect");
    }

    [Fact]
    public async Task Latest_WhenWithingsFails_ReturnsBadGateway()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("a", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Throws(new WithingsException("down"));

        var response = await Client(factory, ApiTestFactory.AliceKey).GetAsync("/api/withings/latest");

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task Latest_UsesOnlyTheCallersTokens()
    {
        var factory = WithWithings("alice,bob");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("alice", Now.AddHours(2)));
        await Connect(factory, ApiTestFactory.BobKey, Tokens("bob", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync("access-alice", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(1, 60m)]);
        _withingsClient.GetReadingsAsync("access-bob", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(1, 80m)]);

        var bobs = await Client(factory, ApiTestFactory.BobKey).GetFromJsonAsync<WithingsReading>("/api/withings/latest");

        bobs!.WeightKg.Should().Be(80m);
    }

    [Fact]
    public async Task Readings_ReturnsTheLast30Days_NewestFirst()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("a", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync("access-a", Now.AddDays(-30), Now, Arg.Any<CancellationToken>())
            .Returns([Reading(26, 69.9m), Reading(2, 69.25m), Reading(500, 71m)]);

        var readings = await Client(factory, ApiTestFactory.AliceKey)
            .GetFromJsonAsync<List<WithingsReading>>("/api/withings/readings");

        readings.Should().Equal(Reading(2, 69.25m), Reading(26, 69.9m), Reading(500, 71m));
    }

    [Fact]
    public async Task Readings_WithNone_ReturnsAnEmptyList()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("a", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<WithingsReading>());

        var readings = await Client(factory, ApiTestFactory.AliceKey)
            .GetFromJsonAsync<List<WithingsReading>>("/api/withings/readings");

        readings.Should().BeEmpty();
    }

    [Fact]
    public async Task Readings_WhenTheAccessTokenHasExpired_Refreshes()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("old", Now.AddSeconds(30)));
        _withingsClient.RefreshAsync("refresh-old", Arg.Any<CancellationToken>()).Returns(Tokens("new", Now.AddHours(3)));
        _withingsClient.GetReadingsAsync("access-new", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(26, 69.25m)]);

        var readings = await Client(factory, ApiTestFactory.AliceKey)
            .GetFromJsonAsync<List<WithingsReading>>("/api/withings/readings");

        readings.Should().Equal(Reading(26, 69.25m));
    }

    [Fact]
    public async Task Readings_WhenTheRefreshIsRefused_AsksToReconnect()
    {
        var factory = WithWithings("alice");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("old", Now.AddSeconds(30)));
        _withingsClient.RefreshAsync("refresh-old", Arg.Any<CancellationToken>()).Throws(new WithingsAuthException("refused"));

        var response = await Client(factory, ApiTestFactory.AliceKey).GetAsync("/api/withings/readings");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<WithingsConflict>())!.Reason.Should().Be("reconnect");
    }

    [Fact]
    public async Task Readings_WithoutAnApiKey_IsUnauthorized_AndForAUserNotEnabled_IsNotFound()
    {
        var factory = WithWithings("alice");

        (await Client(factory, null).GetAsync("/api/withings/readings")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client(factory, ApiTestFactory.BobKey).GetAsync("/api/withings/readings")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Readings_UsesOnlyTheCallersTokens()
    {
        var factory = WithWithings("alice,bob");
        await Connect(factory, ApiTestFactory.AliceKey, Tokens("alice", Now.AddHours(2)));
        await Connect(factory, ApiTestFactory.BobKey, Tokens("bob", Now.AddHours(2)));
        _withingsClient.GetReadingsAsync("access-alice", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(26, 60m)]);
        _withingsClient.GetReadingsAsync("access-bob", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([Reading(26, 80m)]);

        var bobs = await Client(factory, ApiTestFactory.BobKey)
            .GetFromJsonAsync<List<WithingsReading>>("/api/withings/readings");

        bobs.Should().ContainSingle().Which.WeightKg.Should().Be(80m);
    }
}
