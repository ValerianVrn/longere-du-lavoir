using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Mail;
using Microsoft.Extensions.Logging;

namespace Longere.Api.Services.Payments;

public enum WebhookOutcome
{
    Confirmed,
    Expired,
    /// <summary>Already processed (same event replayed, or status already final): nothing done.</summary>
    Duplicate,
    /// <summary>Not for us, unknown booking, unpaid or unexpected amount: acknowledged, nothing done.</summary>
    Ignored,
}

/// <summary>
/// Paid items (baskets, paid event seats, room deposits): en_attente_paiement → confirmee | expiree,
/// only through the signed Stripe webhook (spec section 9). The success page confirms nothing.
/// </summary>
public sealed class PaymentService(
    IPaymentGateway gateway,
    PaymentOptions options,
    IBookingStore store,
    CapacityService capacity,
    Notifier notifier,
    MailOptions site,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<PaymentService> logger)
{
    /// <summary>Creates the Checkout session of a booking already stored as en_attente_paiement, with its places held.</summary>
    /// <returns>The URL to send the visitor to, or null if Stripe failed (the booking is then expired and its places released).</returns>
    public async Task<string?> StartCheckoutAsync(Booking booking, IReadOnlyList<CheckoutLine> lines, string cancelPath, CancellationToken ct)
    {
        var baseUrl = site.SiteUrl.TrimEnd('/');
        var english = booking.Client.Langue == "en";
        var request = new CheckoutRequest(
            tenant.Id,
            booking.Id,
            lines,
            booking.Client.Langue,
            booking.Client.Email,
            $"{baseUrl}{(english ? "/en/thank-you" : "/merci")}?ref={booking.Id}",
            baseUrl + cancelPath,
            clock.GetUtcNow() + options.SessionLifetime);

        CheckoutSession session;
        try
        {
            session = await gateway.CreateCheckoutAsync(request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Checkout session for booking {BookingId} failed: {Error}", booking.Id, ex.GetType().Name);
            var expired = await store.ReplaceAsync(booking.WithStatus(BookingStatus.Expiree, clock.GetUtcNow(), "stripe"), CancellationToken.None);
            await capacity.ReleaseAsync(expired, CancellationToken.None);
            return null;
        }

        await store.ReplaceAsync(booking with { StripeSessionId = session.Id }, ct);
        return session.Url;
    }

    public async Task<WebhookOutcome> HandleAsync(PaymentEvent e, CancellationToken ct)
    {
        if (e.Type is not (PaymentEventTypes.Completed or PaymentEventTypes.Expired))
        {
            return WebhookOutcome.Ignored;
        }

        // One Stripe account can serve several sites: an event for another tenant is acknowledged and left alone.
        if (e.TenantId is not null && e.TenantId != tenant.Id)
        {
            return WebhookOutcome.Ignored;
        }

        var booking = (e.BookingId is null ? null : await store.GetAsync(e.BookingId, ct))
            ?? (string.IsNullOrEmpty(e.SessionId) ? null : await store.FindByStripeSessionAsync(e.SessionId, ct));
        if (booking is null)
        {
            logger.LogWarning("Stripe event {EventId} ({Type}) matches no booking.", e.EventId, e.Type);
            return WebhookOutcome.Ignored;
        }

        var by = "stripe:" + e.EventId;
        if (booking.Historique.Any(h => h.Par == by))
        {
            return WebhookOutcome.Duplicate;
        }

        var target = e.Type == PaymentEventTypes.Completed ? BookingStatus.Confirmee : BookingStatus.Expiree;
        if (!StatusRules.PaymentMay(booking.Statut, target))
        {
            if (booking.Statut != target)
            {
                logger.LogWarning("Stripe event {EventId}: booking {BookingId} is {Status}, not changed to {Target}.", e.EventId, booking.Id, booking.Statut, target);
            }

            return WebhookOutcome.Duplicate;
        }

        if (target == BookingStatus.Confirmee)
        {
            if (e.PaymentStatus != "paid")
            {
                return WebhookOutcome.Ignored;
            }

            if (e.AmountTotal != booking.MontantCentimes)
            {
                logger.LogError("Stripe event {EventId}: amount {Amount} differs from booking {BookingId} ({Expected}); left unconfirmed.", e.EventId, e.AmountTotal, booking.Id, booking.MontantCentimes);
                return WebhookOutcome.Ignored;
            }
        }

        // ETag-guarded: two deliveries of the same event racing → one wins, the other gets a 409, Stripe retries, sees Duplicate.
        var updated = await store.ReplaceAsync(booking.WithStatus(target, clock.GetUtcNow(), by), ct);
        if (target == BookingStatus.Confirmee)
        {
            await notifier.PaidAsync(updated, ct);
            return WebhookOutcome.Confirmed;
        }

        await capacity.ReleaseAsync(updated, ct);
        return WebhookOutcome.Expired;
    }
}
