using System.Net;
using System.Text;
using Api.Integrations.Withings;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Tests.Integrations.Withings;

public class WithingsClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    private const string TokenResponse = """
        {"status":0,"body":{"userid":"12345","access_token":"access-1","refresh_token":"refresh-1",
         "expires_in":10800,"scope":"user.metrics","csrf_token":"x","token_type":"Bearer"}}
        """;

    private readonly FakeHandler _handler = new();
    private readonly WithingsClient _client;

    public WithingsClientTests()
    {
        var options = Options.Create(new WithingsOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret",
            RedirectUri = "https://example.test/api/withings/callback",
            AppUrl = "https://example.test/",
        });
        _client = new WithingsClient(new HttpClient(_handler), options, new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task ExchangeCodeAsync_PostsTheCodeAndReadsTheTokens()
    {
        _handler.ResponseBody = TokenResponse;

        var tokens = await _client.ExchangeCodeAsync("the-code");

        using var _ = new AssertionScope();
        _handler.RequestUri.Should().Be(WithingsClient.TokenUrl);
        var form = QueryHelpers.ParseQuery(_handler.RequestBody);
        form["action"].ToString().Should().Be("requesttoken");
        form["grant_type"].ToString().Should().Be("authorization_code");
        form["client_id"].ToString().Should().Be("client-id");
        form["client_secret"].ToString().Should().Be("client-secret");
        form["code"].ToString().Should().Be("the-code");
        form["redirect_uri"].ToString().Should().Be("https://example.test/api/withings/callback");
        tokens.Should().Be(new WithingsTokens("12345", "access-1", "refresh-1", Now.AddHours(3)));
    }

    [Fact]
    public async Task RefreshAsync_PostsTheRefreshToken()
    {
        _handler.ResponseBody = TokenResponse;

        var tokens = await _client.RefreshAsync("old-refresh");

        using var _ = new AssertionScope();
        var form = QueryHelpers.ParseQuery(_handler.RequestBody);
        form["grant_type"].ToString().Should().Be("refresh_token");
        form["refresh_token"].ToString().Should().Be("old-refresh");
        form["client_secret"].ToString().Should().Be("client-secret");
        tokens.RefreshToken.Should().Be("refresh-1");
    }

    [Fact]
    public async Task ExchangeCodeAsync_AcceptsANumericUserId()
    {
        _handler.ResponseBody = TokenResponse.Replace("\"12345\"", "12345");

        var tokens = await _client.ExchangeCodeAsync("the-code");

        tokens.WithingsUserId.Should().Be("12345");
    }

    [Fact]
    public async Task ExchangeCodeAsync_WhenWithingsReportsAnError_Throws()
    {
        _handler.ResponseBody = """{"status":503,"body":{},"error":"Invalid params"}""";

        var act = () => _client.ExchangeCodeAsync("the-code");

        await act.Should().ThrowAsync<WithingsException>().WithMessage("*503*");
    }

    [Fact]
    public async Task ExchangeCodeAsync_WhenTheHttpCallFails_Throws()
    {
        _handler.StatusCode = HttpStatusCode.InternalServerError;

        var act = () => _client.ExchangeCodeAsync("the-code");

        await act.Should().ThrowAsync<WithingsException>();
    }

    [Fact]
    public async Task ExchangeCodeAsync_WhenTheResponseIsMalformed_Throws()
    {
        _handler.ResponseBody = """{"status":0,"body":{}}""";

        var act = () => _client.ExchangeCodeAsync("the-code");

        await act.Should().ThrowAsync<WithingsException>();
    }

    private class FakeHandler : HttpMessageHandler
    {
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseBody { get; set; } = "{}";
        public string? RequestUri { get; private set; }
        public string RequestBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri!.ToString();
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json"),
            };
        }
    }
}

/// <summary>A clock that stays where it's set.</summary>
public class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
