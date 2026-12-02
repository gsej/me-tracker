using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Api.Integrations.Withings;

/// <summary>
/// Remembers which me-tracker user started each Withings connection. The OAuth callback arrives
/// from the browser without an API key, so the random <c>state</c> value is how it is tied back
/// to the user. Each state works once and only for a short time. Kept in memory: there is a
/// single API instance, and a restart only means connecting again.
/// </summary>
public class WithingsStateStore
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, (string UserId, DateTimeOffset ExpiresAt)> _states = new();
    private readonly TimeProvider _timeProvider;

    public WithingsStateStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public string Create(string userId)
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var (key, entry) in _states)
        {
            if (entry.ExpiresAt <= now)
            {
                _states.TryRemove(key, out _);
            }
        }

        var state = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        _states[state] = (userId, now + Lifetime);
        return state;
    }

    /// <summary>The user who created <paramref name="state"/>, or null if it is unknown, used or expired.</summary>
    public string? Take(string state)
    {
        if (!_states.TryRemove(state, out var entry))
        {
            return null;
        }

        return entry.ExpiresAt > _timeProvider.GetUtcNow() ? entry.UserId : null;
    }
}
