using Api.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Api.Integrations.Withings;

public record WithingsStatus(bool Connected);

public record WithingsConnectResponse(string Url);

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

    private readonly WithingsOptions _options;
    private readonly WithingsStateStore _stateStore;
    private readonly WithingsTokenRepository _tokenRepository;
    private readonly IWithingsClient _client;
    private readonly ILogger<WithingsController> _logger;

    public WithingsController(
        IOptions<WithingsOptions> options,
        WithingsStateStore stateStore,
        WithingsTokenRepository tokenRepository,
        IWithingsClient client,
        ILogger<WithingsController> logger)
    {
        _options = options.Value;
        _stateStore = stateStore;
        _tokenRepository = tokenRepository;
        _client = client;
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
        if (userId == null || !_options.IsEnabledFor(userId))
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

    private string AppUrl(string result) => QueryHelpers.AddQueryString(_options.AppUrl!, "withings", result);
}

/// <summary>
/// Hides the Withings endpoints (404) unless the integration is configured and, once the API key
/// filter has identified the caller, enabled for that user. Runs after authorisation filters.
/// </summary>
public class WithingsAvailabilityFilter : IActionFilter
{
    private readonly WithingsOptions _options;

    public WithingsAvailabilityFilter(IOptions<WithingsOptions> options)
    {
        _options = options.Value;
    }

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!_options.IsConfigured)
        {
            context.Result = new NotFoundResult();
            return;
        }

        if (context.HttpContext.Items.TryGetValue(ApiKeyAuthFilter.UserIdKeyname, out var userId)
            && !_options.IsEnabledFor((string)userId!))
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
