namespace Api.Integrations.Withings;

/// <summary>
/// Configuration for the Withings integration, from the <c>Withings</c> config section
/// (environment variables <c>Withings__ClientId</c> etc.). The integration is off unless all of
/// <see cref="ClientId"/>, <see cref="ClientSecret"/>, <see cref="RedirectUri"/> and
/// <see cref="AppUrl"/> are set, and even then only users listed in <see cref="EnabledUsers"/>
/// can use it.
/// </summary>
public class WithingsOptions
{
    public const string SectionName = "Withings";

    /// <summary>The client ID of the app registered at developer.withings.com.</summary>
    public string? ClientId { get; set; }

    /// <summary>The client secret of the app registered at developer.withings.com.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>The callback URL registered with Withings, e.g. https://host/api/withings/callback.</summary>
    public string? RedirectUri { get; set; }

    /// <summary>Where the callback sends the browser once the user has connected (the app's home page).</summary>
    public string? AppUrl { get; set; }

    /// <summary>Comma-separated me-tracker user IDs allowed to use the integration.</summary>
    public string? EnabledUsers { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(RedirectUri)
        && !string.IsNullOrWhiteSpace(AppUrl);

    public bool IsEnabledFor(string userId) =>
        IsConfigured
        && (EnabledUsers ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(userId, StringComparer.Ordinal);
}
