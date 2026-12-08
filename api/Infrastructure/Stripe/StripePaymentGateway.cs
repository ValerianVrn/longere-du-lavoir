using Longere.Api.Services.Payments;
using Stripe;
using Stripe.Checkout;

namespace Longere.Api.Infrastructure.Stripe;

/// <summary>Stripe Checkout through Stripe.net. Card data never reaches our code; no Stripe script runs on our pages.</summary>
public sealed class StripePaymentGateway(PaymentOptions options) : IPaymentGateway
{
    private readonly SessionService sessions = new(new StripeClient(options.SecretKey));

    public async Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest r, CancellationToken ct)
    {
        var session = await sessions.CreateAsync(ToOptions(r), cancellationToken: ct);
        return new CheckoutSession(session.Id, session.Url);
    }

    internal static SessionCreateOptions ToOptions(CheckoutRequest r) => new()
    {
        Mode = "payment",
        Locale = r.Langue == "en" ? "en" : "fr",
        CustomerEmail = r.Email,
        ClientReferenceId = r.BookingId,
        SuccessUrl = r.SuccessUrl,
        CancelUrl = r.CancelUrl,
        ExpiresAt = r.ExpiresAt.UtcDateTime,
        LineItems = r.Lignes.Select(l => new SessionLineItemOptions
        {
            Quantity = l.Quantite,
            PriceData = new SessionLineItemPriceDataOptions
            {
                Currency = "eur",
                UnitAmount = l.PrixUnitaireCentimes,
                ProductData = new SessionLineItemPriceDataProductDataOptions { Name = l.Libelle },
            },
        }).ToList(),
        Metadata = new Dictionary<string, string> { ["tenantId"] = r.TenantId, ["bookingId"] = r.BookingId },
        PaymentIntentData = new SessionPaymentIntentDataOptions
        {
            Metadata = new Dictionary<string, string> { ["tenantId"] = r.TenantId, ["bookingId"] = r.BookingId },
        },
    };
}

/// <summary>Verifies the Stripe-Signature header (HMAC-SHA256, 5-minute tolerance) with Stripe.net.</summary>
public sealed class StripeEventParser(PaymentOptions options) : IPaymentEventParser
{
    public PaymentEvent Parse(string payload, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(options.WebhookSecret))
        {
            throw new InvalidSignatureException("STRIPE_WEBHOOK_SECRET is not set.");
        }

        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            throw new InvalidSignatureException("Missing Stripe-Signature header.");
        }

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(payload, signatureHeader, options.WebhookSecret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            throw new InvalidSignatureException(ex.Message);
        }

        var session = stripeEvent.Data.Object as Session;
        string? Meta(string key) => session?.Metadata is { } m && m.TryGetValue(key, out var v) ? v : null;
        return new PaymentEvent(
            stripeEvent.Id,
            stripeEvent.Type,
            session?.Id ?? string.Empty,
            Meta("tenantId"),
            Meta("bookingId") ?? session?.ClientReferenceId,
            session?.PaymentStatus,
            session?.AmountTotal);
    }
}

/// <summary>
/// Local runs and demos without Stripe keys: no session is created, the visitor goes straight to the thank-you page
/// and the booking stays "en_attente_paiement" until a (signed) webhook event says otherwise.
/// </summary>
public sealed class OfflinePaymentGateway : IPaymentGateway
{
    public Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest r, CancellationToken ct) =>
        Task.FromResult(new CheckoutSession("cs_offline_" + r.BookingId, r.SuccessUrl));
}
