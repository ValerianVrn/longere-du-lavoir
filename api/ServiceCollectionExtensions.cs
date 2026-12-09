using Longere.Api.Infrastructure;
using Longere.Api.Infrastructure.Mail;
using Longere.Api.Services.Devis;
using Longere.Api.Services.Mail;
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
        services.AddSingleton(TimeProvider.System);

        var mail = new MailOptions
        {
            BrevoApiKey = configuration["BREVO_API_KEY"],
            From = configuration["MAIL_FROM"] ?? new MailOptions().From,
            FromName = configuration["MAIL_FROM_NAME"] ?? new MailOptions().FromName,
            MerchantEmail = configuration["MERCHANT_EMAIL"] ?? new MailOptions().MerchantEmail,
            SiteUrl = configuration["SITE_URL"] ?? new MailOptions().SiteUrl,
        };
        services.AddSingleton(mail);
        if (string.IsNullOrWhiteSpace(mail.BrevoApiKey))
        {
            services.AddSingleton<IEmailSender, LogOnlyEmailSender>();
        }
        else
        {
            services.AddHttpClient<IEmailSender, BrevoEmailSender>();
        }

        services.AddSingleton<DevisService>();
        return services;
    }
}
