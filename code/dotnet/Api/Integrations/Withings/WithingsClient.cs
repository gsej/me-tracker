using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Api.Integrations.Withings;

/// <summary>A user's Withings OAuth tokens.</summary>
/// <param name="WithingsUserId">Withings' own ID for the user; it never changes.</param>
/// <param name="ExpiresAt">When <paramref name="AccessToken"/> expires (about 3 hours after issue).</param>
public record WithingsTokens(string WithingsUserId, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>One weigh-in: weight, plus fat (%) and bone (kg) when the scale measured them.</summary>
public record WithingsReading(DateTimeOffset Date, decimal WeightKg, decimal? FatPercent, decimal? BoneKg);

/// <summary>A call to Withings failed, or returned something that couldn't be understood.</summary>
public class WithingsException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Withings rejected the credentials: the access or refresh token is invalid or revoked.</summary>
public class WithingsAuthException(string message) : WithingsException(message);

public interface IWithingsClient
{
    /// <summary>Swaps the code from the OAuth callback for tokens. The code is only valid for 30 seconds.</summary>
    Task<WithingsTokens> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a new access token. Withings also issues a new refresh token every time, and the old
    /// one stops working soon after, so the caller must store the returned tokens.
    /// Throws <see cref="WithingsAuthException"/> if Withings refuses the refresh token.
    /// </summary>
    Task<WithingsTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// The weigh-ins between <paramref name="start"/> and <paramref name="end"/>, skipping deleted
    /// ones and any without a weight. Throws <see cref="WithingsAuthException"/> if Withings
    /// rejects the access token.
    /// </summary>
    Task<IReadOnlyList<WithingsReading>> GetReadingsAsync(
        string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken = default);
}

/// <summary>Talks to the Withings API (https://developer.withings.com).</summary>
public class WithingsClient : IWithingsClient
{
    public const string TokenUrl = "https://wbsapi.withings.net/v2/oauth2";
    public const string MeasureUrl = "https://wbsapi.withings.net/measure";

    // Withings measure types: weight (kg), fat ratio (%), bone mass (kg).
    private const int WeightType = 1;
    private const int FatRatioType = 6;
    private const int BoneMassType = 88;

    // Body "status" values that mean the access token was not accepted.
    private static readonly HashSet<int> AuthFailureStatuses = [100, 101, 102, 200, 401];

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

    public async Task<IReadOnlyList<WithingsReading>> GetReadingsAsync(
        string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken = default)
    {
        var body = await PostAsync(MeasureUrl, new Dictionary<string, string>
        {
            ["action"] = "getmeas",
            ["meastypes"] = $"{WeightType},{FatRatioType},{BoneMassType}",
            ["category"] = "1", // real measurements, not user objectives
            ["startdate"] = start.ToUnixTimeSeconds().ToString(),
            ["enddate"] = end.ToUnixTimeSeconds().ToString(),
        }, accessToken, AuthFailureStatuses.Contains, "measure request", cancellationToken);

        try
        {
            var readings = new List<WithingsReading>();
            foreach (var group in body["measuregrps"]!.AsArray())
            {
                if (group!["deleted"]?.GetValue<int>() == 1)
                {
                    continue;
                }

                var weight = FindMeasure(group, WeightType);
                if (weight == null)
                {
                    continue;
                }

                readings.Add(new WithingsReading(
                    DateTimeOffset.FromUnixTimeSeconds(group["date"]!.GetValue<long>()),
                    weight.Value,
                    FindMeasure(group, FatRatioType),
                    FindMeasure(group, BoneMassType)));
            }
            return readings;
        }
        catch (Exception ex) when (ex is not WithingsException)
        {
            throw new WithingsException("Withings measure response could not be read.", ex);
        }
    }

    /// <summary>A measure's real value, which Withings sends as value × 10^unit.</summary>
    private static decimal? FindMeasure(JsonNode group, int type)
    {
        foreach (var measure in group["measures"]!.AsArray())
        {
            if (measure!["type"]!.GetValue<int>() != type)
            {
                continue;
            }

            decimal value = measure["value"]!.GetValue<long>();
            var unit = measure["unit"]!.GetValue<int>();
            for (var i = 0; i < Math.Abs(unit); i++)
            {
                value = unit < 0 ? value / 10 : value * 10;
            }
            return value;
        }
        return null;
    }

    private async Task<WithingsTokens> RequestTokenAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        // Any refusal of a code or refresh token means the user has to connect again.
        var body = await PostAsync(TokenUrl, form, accessToken: null, _ => true, "token request", cancellationToken);
        try
        {
            return new WithingsTokens(
                // userid has been sent both as a number and as a string; ToString() handles either.
                body["userid"]!.ToString(),
                body["access_token"]!.GetValue<string>(),
                body["refresh_token"]!.GetValue<string>(),
                _timeProvider.GetUtcNow().AddSeconds(body["expires_in"]!.GetValue<int>()));
        }
        catch (Exception ex)
        {
            throw new WithingsException("Withings token response could not be read.", ex);
        }
    }

    /// <summary>
    /// Posts a form and returns the response's "body". Withings reports errors in the body's
    /// "status" (0 = success), usually with HTTP 200; <paramref name="isAuthFailure"/> picks the
    /// statuses that become a <see cref="WithingsAuthException"/>.
    /// </summary>
    private async Task<JsonNode> PostAsync(
        string url,
        Dictionary<string, string> form,
        string? accessToken,
        Func<int, bool> isAuthFailure,
        string description,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        if (accessToken != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new WithingsAuthException($"Withings {description} was refused with HTTP 401.");
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new WithingsException($"Withings {description} failed with HTTP {(int)response.StatusCode}.");
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        JsonNode json;
        int status;
        try
        {
            json = JsonNode.Parse(content)!;
            status = json["status"]!.GetValue<int>();
        }
        catch (Exception ex)
        {
            throw new WithingsException($"Withings {description} response could not be read.", ex);
        }

        if (status != 0)
        {
            var message = $"Withings {description} failed with status {status}: {json["error"]}";
            throw isAuthFailure(status) ? new WithingsAuthException(message) : new WithingsException(message);
        }

        return json["body"] ?? throw new WithingsException($"Withings {description} response had no body.");
    }
}
