using Longere.Api.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Longere.Api;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the API services. Fails fast if required settings are missing.</summary>
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        // Built eagerly so a missing TENANT_ID stops the host at startup, not on the first request.
        services.AddSingleton<ITenantContext>(new TenantContext(configuration));
        return services;
    }
}
