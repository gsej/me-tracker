using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Api.Integrations.Withings;

/// <summary>A user's Withings OAuth tokens.</summary>
/// <param name="WithingsUserId">Withings' own ID for the user; it never changes.</param>
/// <param name="ExpiresAt">When <paramref name="AccessToken"/> expires (about 3 hours after issue).</param>
public record WithingsTokens(string WithingsUserId, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>A call to Withings failed, or returned something that couldn't be understood.</summary>
public class WithingsException(string message, Exception? inner = null) : Exception(message, inner);

public interface IWithingsClient
{
    /// <summary>Swaps the code from the OAuth callback for tokens. The code is only valid for 30 seconds.</summary>
    Task<WithingsTokens> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a new access token. Withings also issues a new refresh token every time, and the old
    /// one stops working soon after, so the caller must store the returned tokens.
    /// </summary>
    Task<WithingsTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
}

/// <summary>Talks to the Withings API (https://developer.withings.com).</summary>
public class WithingsClient : IWithingsClient
{
    public const string TokenUrl = "https://wbsapi.withings.net/v2/oauth2";

    private readonly HttpClient _httpClient;
    private readonly WithingsOptions _options;
    private readonly TimeProvider _timeProvider;

    public WithingsClient(HttpClient httpClient, IOptions<WithingsOptions> options, TimeProvider timeProvider)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public Task<WithingsTokens> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default) =>
        RequestTokenAsync(new Dictionary<string, string>
        {
            ["action"] = "requesttoken",
            ["grant_type"] = "authorization_code",
            ["client_id"] = _options.ClientId!,
            ["client_secret"] = _options.ClientSecret!,
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri!,
        }, cancellationToken);

    public Task<WithingsTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        RequestTokenAsync(new Dictionary<string, string>
        {
            ["action"] = "requesttoken",
            ["grant_type"] = "refresh_token",
            ["client_id"] = _options.ClientId!,
            ["client_secret"] = _options.ClientSecret!,
            ["refresh_token"] = refreshToken,
        }, cancellationToken);

    private async Task<WithingsTokens> RequestTokenAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsync(TokenUrl, new FormUrlEncodedContent(form), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new WithingsException($"Withings token request failed with HTTP {(int)response.StatusCode}.");
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            // Withings reports errors in the body's "status" (0 = success), usually with HTTP 200.
            var json = JsonNode.Parse(content)!;
            var status = json["status"]!.GetValue<int>();
            if (status != 0)
            {
                throw new WithingsException($"Withings token request failed with status {status}: {json["error"]}");
            }

            var body = json["body"]!;
            return new WithingsTokens(
                // userid has been sent both as a number and as a string; ToString() handles either.
                body["userid"]!.ToString(),
                body["access_token"]!.GetValue<string>(),
                body["refresh_token"]!.GetValue<string>(),
                _timeProvider.GetUtcNow().AddSeconds(body["expires_in"]!.GetValue<int>()));
        }
        catch (Exception ex) when (ex is not WithingsException)
        {
            throw new WithingsException("Withings token response could not be read.", ex);
        }
    }
}
