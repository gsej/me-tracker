using Api.DataAccess;
using Api.Filters;

namespace Api;

/// <summary>
/// Makes the user named by <c>Admin:InitialUser</c> (env <c>Admin__InitialUser</c>) an admin
/// at startup, but only while the database has no admin at all: a new database, or one from
/// before admins existed. Once any admin exists the setting does nothing.
/// </summary>
public static class InitialAdmin
{
    public const string ConfigKey = "Admin:InitialUser";

    public static void Ensure(WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(InitialAdmin));
        var userId = app.Configuration[ConfigKey]?.Trim();

        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserRepository>();

        if (!string.IsNullOrEmpty(userId)
            && users.EnsureInitialAdminAsync(userId, ApiKeyAuthFilter.SeededHeightInCm).GetAwaiter().GetResult())
        {
            logger.LogInformation("Made {UserId} the initial admin ({ConfigKey})", userId, ConfigKey);
        }
        else if (!users.AnyAdminAsync().GetAwaiter().GetResult())
        {
            logger.LogWarning("There is no admin user; set {ConfigKey} to make one", ConfigKey);
        }
    }
}
