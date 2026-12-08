using Longere.Api.Infrastructure.Stripe;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Payments;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

/// <summary>Webhook rules: only a signed "completed" event confirms, replays change nothing, "expired" frees the places.</summary>
public sealed class PaymentWebhookTests
{
    private static PaymentEvent Completed(Booking b, string eventId = "evt_1", long? amount = null, string tenant = "demo", string status = "paid") =>
        new(eventId, PaymentEventTypes.Completed, b.StripeSessionId!, tenant, b.Id, status, amount ?? b.MontantCentimes);

    private static PaymentEvent Expired(Booking b, string eventId = "evt_2") =>
        new(eventId, PaymentEventTypes.Expired, b.StripeSessionId!, "demo", b.Id, "unpaid", null);

    [Fact]
    public async Task Completed_payment_confirms_and_mails_once()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();

        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(Completed(order), CancellationToken.None));
        var stored = (await app.Bookings.GetAsync(order.Id, CancellationToken.None))!;
        Assert.Equal(BookingStatus.Confirmee, stored.Statut);
        Assert.Equal("stripe:evt_1", stored.Historique[^1].Par);
        Assert.Equal(2, app.Mail.Sent.Count); // customer + merchant
        Assert.Contains(app.Mail.Sent, m => m.Subject.StartsWith("Panier payé à préparer", StringComparison.Ordinal));

        // Stripe delivers at least once: the same event again, then another event for the same session.
        Assert.Equal(WebhookOutcome.Duplicate, await app.Payments.HandleAsync(Completed(order), CancellationToken.None));
        Assert.Equal(WebhookOutcome.Duplicate, await app.Payments.HandleAsync(Completed(order, "evt_9"), CancellationToken.None));
        Assert.Equal(2, app.Mail.Sent.Count);
    }

    [Fact]
    public async Task Expired_session_releases_the_slot()
    {
        var app = new TestApp(pickupCapacity: 1);
        var order = await app.CreateBasketAsync();

        Assert.Equal(WebhookOutcome.Expired, await app.Payments.HandleAsync(Expired(order), CancellationToken.None));
        Assert.Equal(BookingStatus.Expiree, (await app.Bookings.GetAsync(order.Id, CancellationToken.None))!.Statut);
        await app.CreateBasketAsync(); // the only place is free again

        // Replayed: the place is not released twice.
        Assert.Equal(WebhookOutcome.Duplicate, await app.Payments.HandleAsync(Expired(order), CancellationToken.None));
        var friday = (await app.Baskets.AvailabilityAsync(CancellationToken.None)).Jours.Single(d => d.Date == "2026-12-11");
        Assert.Equal(0, friday.Creneaux.Single(c => c.Heure == "17:30").Restant);
    }

    [Fact]
    public async Task Expired_event_after_payment_changes_nothing()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        await app.Payments.HandleAsync(Completed(order), CancellationToken.None);
        Assert.Equal(WebhookOutcome.Duplicate, await app.Payments.HandleAsync(Expired(order), CancellationToken.None));
        Assert.Equal(BookingStatus.Confirmee, (await app.Bookings.GetAsync(order.Id, CancellationToken.None))!.Statut);
    }

    [Fact]
    public async Task Wrong_amount_unpaid_or_other_tenant_confirms_nothing()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        Assert.Equal(WebhookOutcome.Ignored, await app.Payments.HandleAsync(Completed(order, amount: 100), CancellationToken.None));
        Assert.Equal(WebhookOutcome.Ignored, await app.Payments.HandleAsync(Completed(order, "evt_3", status: "unpaid"), CancellationToken.None));
        Assert.Equal(WebhookOutcome.Ignored, await app.Payments.HandleAsync(Completed(order, "evt_4", tenant: "autre"), CancellationToken.None));
        Assert.Equal(WebhookOutcome.Ignored, await app.Payments.HandleAsync(
            new PaymentEvent("evt_5", "payment_intent.succeeded", "", "demo", order.Id, "paid", order.MontantCentimes), CancellationToken.None));
        Assert.Equal(BookingStatus.EnAttentePaiement, (await app.Bookings.GetAsync(order.Id, CancellationToken.None))!.Statut);
        Assert.Empty(app.Mail.Sent);
    }

    [Fact]
    public async Task Booking_is_found_by_session_when_metadata_is_missing()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        var e = new PaymentEvent("evt_1", PaymentEventTypes.Completed, order.StripeSessionId!, null, null, "paid", order.MontantCentimes);
        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(e, CancellationToken.None));
    }

    [Fact]
    public async Task Unknown_booking_is_acknowledged()
    {
        var app = new TestApp();
        var e = new PaymentEvent("evt_1", PaymentEventTypes.Completed, "cs_x", "demo", "cmd_nope", "paid", 100);
        Assert.Equal(WebhookOutcome.Ignored, await app.Payments.HandleAsync(e, CancellationToken.None));
    }

    [Fact]
    public async Task Merchant_cannot_confirm_an_unpaid_order()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        var result = await app.Admin.ChangeStatusAsync(order.Id, BookingStatus.Confirmee, "patron", CancellationToken.None);
        Assert.IsType<Longere.Api.Services.Admin.StatusChangeResult.InvalidTransition>(result);
    }

    [Fact]
    public async Task Paid_event_seats_are_confirmed_by_the_webhook()
    {
        var app = new TestApp();
        var created = Assert.IsType<Longere.Api.Services.Evenements.EventBookingResult.Created>(
            await app.Events.CreateAsync(TestApp.EventRequest("contes", 2, "en"), CancellationToken.None));
        var b = (await app.Bookings.GetAsync(created.Booking.Id, CancellationToken.None))!;
        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(Completed(b), CancellationToken.None));
        var customer = app.Mail.Sent.Single(m => m.To.Email == "claire@example.test");
        Assert.Contains("Paid online: €36", customer.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Concurrent_delivery_of_the_same_event_is_applied_once()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        var outcomes = new List<object>();
        foreach (var task in new[] { app.Payments.HandleAsync(Completed(order), CancellationToken.None), app.Payments.HandleAsync(Completed(order), CancellationToken.None) })
        {
            try
            {
                outcomes.Add(await task);
            }
            catch (ConcurrencyException ex)
            {
                outcomes.Add(ex); // the function answers 409, Stripe retries and sees Duplicate
            }
        }

        Assert.Single(outcomes, o => o is WebhookOutcome.Confirmed);
        Assert.Equal(2, app.Mail.Sent.Count);
    }
}

public sealed class StripeEventParserTests
{
    private static readonly StripeEventParser Parser = new(new PaymentOptions { WebhookSecret = StripeSignature.Secret });

    [Fact]
    public void Valid_signature_gives_the_event()
    {
        var payload = StripeSignature.SessionEvent(PaymentEventTypes.Completed, "cs_test_1", "cmd_abc", amount: 5250, eventId: "evt_42");
        var e = Parser.Parse(payload, StripeSignature.Header(payload));
        Assert.Equal(new PaymentEvent("evt_42", PaymentEventTypes.Completed, "cs_test_1", "demo", "cmd_abc", "paid", 5250), e);
    }

    [Fact]
    public void Tampered_payload_is_rejected()
    {
        var payload = StripeSignature.SessionEvent(PaymentEventTypes.Completed, "cs_test_1", "cmd_abc", amount: 5250);
        var header = StripeSignature.Header(payload);
        Assert.Throws<InvalidSignatureException>(() => Parser.Parse(payload.Replace("5250", "1", StringComparison.Ordinal), header));
    }

    [Fact]
    public void Wrong_secret_missing_header_or_old_timestamp_is_rejected()
    {
        var payload = StripeSignature.SessionEvent(PaymentEventTypes.Completed, "cs_test_1", "cmd_abc");
        Assert.Throws<InvalidSignatureException>(() => Parser.Parse(payload, StripeSignature.Header(payload, "whsec_other")));
        Assert.Throws<InvalidSignatureException>(() => Parser.Parse(payload, null));
        Assert.Throws<InvalidSignatureException>(() => Parser.Parse(payload, StripeSignature.Header(payload, at: DateTimeOffset.UtcNow.AddMinutes(-10))));
    }

    [Fact]
    public void Missing_webhook_secret_rejects_everything()
    {
        var parser = new StripeEventParser(new PaymentOptions());
        var payload = StripeSignature.SessionEvent(PaymentEventTypes.Completed, "cs_test_1", "cmd_abc");
        Assert.Throws<InvalidSignatureException>(() => parser.Parse(payload, StripeSignature.Header(payload)));
    }

    [Fact]
    public void Session_options_carry_tenant_and_booking_and_never_trust_the_client()
    {
        var options = StripePaymentGateway.ToOptions(new CheckoutRequest(
            "demo", "cmd_abc", [new CheckoutLine("Caramel", 650, 2)], "en", "c@example.test", "https://s/ok", "https://s/ko", new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero)));
        Assert.Equal("payment", options.Mode);
        Assert.Equal("en", options.Locale);
        Assert.Equal("cmd_abc", options.ClientReferenceId);
        Assert.Equal("demo", options.Metadata["tenantId"]);
        Assert.Equal("cmd_abc", options.Metadata["bookingId"]);
        var item = Assert.Single(options.LineItems);
        Assert.Equal((650L, 2L, "eur"), (item.PriceData.UnitAmount!.Value, item.Quantity!.Value, item.PriceData.Currency));
        Assert.Equal(new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc), options.ExpiresAt);
    }
}
