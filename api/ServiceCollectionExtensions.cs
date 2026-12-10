using Longere.Api.Infrastructure;
using Longere.Api.Infrastructure.Cosmos;
using Longere.Api.Infrastructure.GitHub;
using Longere.Api.Infrastructure.InMemory;
using Longere.Api.Infrastructure.Mail;
using Longere.Api.Infrastructure.Stripe;
using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Chambres;
using Longere.Api.Services.Content;
using Longere.Api.Services.ContentEditing;
using Longere.Api.Services.Devis;
using Longere.Api.Services.Evenements;
using Longere.Api.Services.Mail;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Payments;
using Longere.Api.Services.Tables;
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
        services.AddSingleton<IContentCatalog>(new ContentCatalog(
            ContentCatalog.LoadEmbedded(),
            includeDemo: string.Equals(configuration["DEMO_MODE"], "true", StringComparison.OrdinalIgnoreCase)));

        AddMail(services, configuration);
        AddStores(services, configuration);
        AddPayments(services, configuration);
        AddContentEditing(services, configuration);

        services.AddSingleton(new DemoOptions(string.Equals(configuration["DEMO_MODE"], "true", StringComparison.OrdinalIgnoreCase)));
        services.AddSingleton<Notifier>();
        services.AddSingleton<CapacityService>();
        services.AddSingleton<RateLimiter>();
        services.AddSingleton<TableSlots>();
        services.AddSingleton<TableBookingService>();
        services.AddSingleton<AdminService>();
        services.AddSingleton<DemoService>();
        services.AddSingleton<DevisService>();
        services.AddSingleton<PaymentService>();
        services.AddSingleton<PickupSlots>();
        services.AddSingleton<BasketOrderService>();
        services.AddSingleton<EventBookingService>();
        services.AddSingleton(new CalendarOptions { Secret = configuration["ICAL_SECRET"] });
        services.AddSingleton<RoomNights>();
        services.AddSingleton<RoomBookingService>();
        services.AddSingleton<RoomCalendarService>();
        return services;
    }

    private static void AddMail(IServiceCollection services, IConfiguration configuration)
    {
        var defaults = new MailOptions();
        var mail = new MailOptions
        {
            BrevoApiKey = configuration["BREVO_API_KEY"],
            From = configuration["MAIL_FROM"] ?? defaults.From,
            FromName = configuration["MAIL_FROM_NAME"] ?? defaults.FromName,
            MerchantEmail = configuration["MERCHANT_EMAIL"] ?? defaults.MerchantEmail,
            SiteUrl = configuration["SITE_URL"] ?? defaults.SiteUrl,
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
    }

    private static void AddPayments(IServiceCollection services, IConfiguration configuration)
    {
        var payments = new PaymentOptions
        {
            SecretKey = configuration["STRIPE_SECRET_KEY"],
            WebhookSecret = configuration["STRIPE_WEBHOOK_SECRET"],
        };
        services.AddSingleton(payments);
        services.AddSingleton<IPaymentEventParser, StripeEventParser>();
        if (string.IsNullOrWhiteSpace(payments.SecretKey))
        {
            // No key: orders are stored as awaiting payment and the visitor lands on the thank-you page.
            services.AddSingleton<IPaymentGateway, OfflinePaymentGateway>();
        }
        else
        {
            services.AddSingleton<IPaymentGateway, StripePaymentGateway>();
        }
    }

    /// <summary>Content editing in /admin (ADR 0007): the GitHub App client when its four settings are set, else editing is off.</summary>
    private static void AddContentEditing(IServiceCollection services, IConfiguration configuration)
    {
        var options = new ContentEditingOptions
        {
            AppId = configuration["GITHUB_APP_ID"],
            PrivateKey = configuration["GITHUB_APP_PRIVATE_KEY"],
            Repo = configuration["GITHUB_REPO"],
            Branch = configuration["CONTENT_BRANCH"],
        };
        services.AddSingleton(options);
        services.AddSingleton(ContentSchemas.LoadEmbedded());
        services.AddSingleton<ContentEditingService>();
        if (options.Enabled)
        {
            services.AddHttpClient(GitHubAppToken.HttpClientName, c =>
            {
                c.BaseAddress = new Uri("https://api.github.com/");
                c.Timeout = TimeSpan.FromSeconds(30);
            });
            services.AddSingleton<GitHubAppToken>();
            services.AddSingleton<IContentRepository, GitHubContentRepository>();
        }
        else
        {
            services.AddSingleton<IContentRepository, DisabledContentRepository>();
        }
    }

    private static void AddStores(IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration["COSMOS_CONNECTION_STRING"];
        if (string.IsNullOrWhiteSpace(connection))
        {
            // Local runs without Cosmos: data lives in memory until the host stops.
            services.AddSingleton<InMemoryDatabase>();
            services.AddSingleton<IBookingStore, InMemoryBookingStore>();
            services.AddSingleton<ICounterStore, InMemoryCounterStore>();
            return;
        }

        services.AddSingleton(new CosmosSetup(new CosmosOptions
        {
            ConnectionString = connection,
            Database = configuration["COSMOS_DATABASE"] ?? "longere",
            GatewayMode = string.Equals(configuration["COSMOS_GATEWAY_MODE"], "true", StringComparison.OrdinalIgnoreCase),
        }));
        services.AddSingleton<IBookingStore, CosmosBookingStore>();
        services.AddSingleton<ICounterStore, CosmosCounterStore>();
    }
}
