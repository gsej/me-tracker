using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Api.Integrations.Withings;

public static class WithingsServiceCollectionExtensions
{
    /// <summary>
    /// Registers everything the Withings integration needs. Its controller is found like any
    /// other, but answers 404 until the <c>Withings</c> config section is filled in (options are
    /// read per request, so this works however configuration is supplied).
    /// </summary>
    public static IServiceCollection AddWithingsIntegration(this IServiceCollection services)
    {
        services.AddOptions<WithingsOptions>().BindConfiguration(WithingsOptions.SectionName);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<WithingsStateStore>();
        services.AddScoped<WithingsAvailabilityFilter>();
        services.AddHttpClient<IWithingsClient, WithingsClient>();
        services.AddScoped(sp =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>()["SqliteConnectionString"];
            return new WithingsTokenRepository(connectionString!);
        });
        return services;
    }
}
