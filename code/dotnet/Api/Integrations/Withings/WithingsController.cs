using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Api.Integrations.Withings;

public record WithingsStatus(bool Connected);

public record WithingsConnectResponse(string Url);

/// <summary>Why <c>latest</c> or <c>readings</c> answered 409: never connected, or Withings no longer accepts the tokens.</summary>
public record WithingsConflict(string Reason);

/// <summary>
/// Connects a me-tracker user to their Withings account (OAuth authorisation-code flow).
/// Every endpoint returns 404 when the integration isn't configured, or isn't enabled for the
/// calling user (see <see cref="WithingsAvailabilityFilter"/>), so a client can treat 404 as
/// "no Withings here".
/// </summary>
[ApiController]
[Route("api/withings")]
[ServiceFilter(typeof(WithingsAvailabilityFilter))]
public class WithingsController : ControllerBase
{
    public const string AuthorizeUrl = "https://account.withings.com/oauth2_user/authorize2";

    /// <summary>How far back <c>latest</c> looks. The browser decides whether the reading is "today".</summary>
    public static readonly TimeSpan LatestWindow = TimeSpan.FromHours(48);

    /// <summary>How far back <c>readings</c> looks.</summary>
    public static readonly TimeSpan ReadingsWindow = TimeSpan.FromDays(30);

    /// <summary>Refresh the access token if it expires within this long, rather than let a call fail.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);

    private readonly WithingsOptions _options;
    private readonly WithingsStateStore _stateStore;
    private readonly WithingsTokenRepository _tokenRepository;
    private readonly IWithingsClient _client;
    private readonly UserRepository _userRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WithingsController> _logger;

    public WithingsController(
        IOptions<WithingsOptions> options,
        WithingsStateStore stateStore,
        WithingsTokenRepository tokenRepository,
        IWithingsClient client,
        UserRepository userRepository,
        TimeProvider timeProvider,
        ILogger<WithingsController> logger)
    {
        _options = options.Value;
        _stateStore = stateStore;
        _tokenRepository = tokenRepository;
        _client = client;
        _userRepository = userRepository;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private string UserId => (string)HttpContext.Items[ApiKeyAuthFilter.UserIdKeyname]!;

    /// <summary>Whether the calling user has connected their Withings account.</summary>
    [HttpGet("status")]
    [ServiceFilter(typeof(ApiKeyAuthFilter))]
    public async Task<WithingsStatus> GetStatus()
    {
        var tokens = await _tokenRepository.GetAsync(UserId);
        return new WithingsStatus(tokens != null);
    }

    /// <summary>The Withings page to send the browser to, to connect the calling user.</summary>
    [HttpGet("connect")]
    [ServiceFilter(typeof(ApiKeyAuthFilter))]
    public WithingsConnectResponse Connect()
    {
        var state = _stateStore.Create(UserId);
        var url = QueryHelpers.AddQueryString(AuthorizeUrl, new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = _options.ClientId,
            ["scope"] = "user.metrics",
            ["redirect_uri"] = _options.RedirectUri,
            ["state"] = state,
        });
        return new WithingsConnectResponse(url);
    }

    /// <summary>
    /// Where Withings sends the browser back to. No API key: <paramref name="state"/> identifies
    /// the user. Ends by redirecting to the app with <c>?withings=connected|cancelled|failed</c>.
    /// </summary>
    [HttpGet("callback")]
    public async Task<IActionResult> Callback(string? code, string? state, string? error)
    {
        var userId = state == null ? null : _stateStore.Take(state);
        if (userId == null || !await WithingsAvailabilityFilter.IsEnabledForAsync(_userRepository, userId))
        {
            return BadRequest("Unknown or expired Withings connection request. Start again from me-tracker.");
        }

        if (error != null || string.IsNullOrEmpty(code))
        {
            return Redirect(AppUrl("cancelled"));
        }

        try
        {
            var tokens = await _client.ExchangeCodeAsync(code, HttpContext.RequestAborted);
            await _tokenRepository.SaveAsync(userId, tokens);
            return Redirect(AppUrl("connected"));
        }
        catch (WithingsException ex)
        {
            _logger.LogWarning(ex, "Connecting Withings failed for {UserId}", userId);
            return Redirect(AppUrl("failed"));
        }
    }

    /// <summary>
    /// The calling user's latest weigh-in from the last <see cref="LatestWindow"/>: 200 with the
    /// reading, 204 if there is none. Fails as <see cref="RespondWithReadingsAsync"/> says.
    /// </summary>
    [HttpGet("latest")]
    [ServiceFilter(typeof(ApiKeyAuthFilter))]
    public Task<IActionResult> GetLatest() =>
        RespondWithReadingsAsync(LatestWindow, readings =>
            readings.MaxBy(reading => reading.Date) is { } latest ? Ok(latest) : NoContent());

    /// <summary>
    /// The calling user's weigh-ins from the last <see cref="ReadingsWindow"/>, newest first, for
    /// importing ones that were missed. Fails as <see cref="RespondWithReadingsAsync"/> says.
    /// </summary>
    [HttpGet("readings")]
    [ServiceFilter(typeof(ApiKeyAuthFilter))]
    public Task<IActionResult> GetReadings() =>
        RespondWithReadingsAsync(ReadingsWindow, readings =>
            Ok(readings.OrderByDescending(reading => reading.Date)));

    /// <summary>
    /// Fetches the calling user's weigh-ins from the last <paramref name="window"/> and answers with
    /// <paramref name="respond"/>, or 409 if the user must (re)connect, or 502 if Withings fails.
    /// Refreshes the access token when needed, saving the new tokens straight away (Withings
    /// replaces the refresh token on every refresh).
    /// </summary>
    private async Task<IActionResult> RespondWithReadingsAsync(
        TimeSpan window, Func<IReadOnlyList<WithingsReading>, IActionResult> respond)
    {
        var userId = UserId;
        var cancellationToken = HttpContext.RequestAborted;
        var tokens = await _tokenRepository.GetAsync(userId);
        if (tokens == null)
        {
            return Conflict(new WithingsConflict("not-connected"));
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            if (tokens.ExpiresAt <= now + RefreshMargin)
            {
                tokens = await RefreshAsync(userId, tokens, cancellationToken);
            }

            try
            {
                return respond(await _client.GetReadingsAsync(tokens.AccessToken, now - window, now, cancellationToken));
            }
            catch (WithingsAuthException)
            {
                // The token can be revoked or expired early; one refresh and retry before giving up.
                tokens = await RefreshAsync(userId, tokens, cancellationToken);
                return respond(await _client.GetReadingsAsync(tokens.AccessToken, now - window, now, cancellationToken));
            }
        }
        catch (WithingsAuthException ex)
        {
            _logger.LogWarning(ex, "Withings no longer accepts the tokens for {UserId}", userId);
            return Conflict(new WithingsConflict("reconnect"));
        }
        catch (WithingsException ex)
        {
            _logger.LogWarning(ex, "Fetching from Withings failed for {UserId}", userId);
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }

    private async Task<WithingsTokens> RefreshAsync(string userId, WithingsTokens tokens, CancellationToken cancellationToken)
    {
        var refreshed = await _client.RefreshAsync(tokens.RefreshToken, cancellationToken);
        await _tokenRepository.SaveAsync(userId, refreshed);
        return refreshed;
    }

    private string AppUrl(string result) => QueryHelpers.AddQueryString(_options.AppUrl!, "withings", result);
}

/// <summary>
/// Hides the Withings endpoints (404) unless the integration is configured and, once the API key
/// filter has identified the caller, enabled for that user (<c>Users.WithingsEnabled</c>, set by
/// an admin). Runs after authorisation filters.
/// </summary>
public class WithingsAvailabilityFilter : IAsyncActionFilter
{
    private readonly WithingsOptions _options;
    private readonly UserRepository _userRepository;

    public WithingsAvailabilityFilter(IOptions<WithingsOptions> options, UserRepository userRepository)
    {
        _options = options.Value;
        _userRepository = userRepository;
    }

    /// <summary>Whether an admin has turned Withings on for <paramref name="userId"/>.</summary>
    public static async Task<bool> IsEnabledForAsync(UserRepository userRepository, string userId) =>
        (await userRepository.GetByIdAsync(userId))?.WithingsEnabled == true;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_options.IsConfigured)
        {
            context.Result = new NotFoundResult();
            return;
        }

        if (context.HttpContext.Items.TryGetValue(ApiKeyAuthFilter.UserIdKeyname, out var userId)
            && !await IsEnabledForAsync(_userRepository, (string)userId!))
        {
            context.Result = new NotFoundResult();
            return;
        }

        await next();
    }
}
