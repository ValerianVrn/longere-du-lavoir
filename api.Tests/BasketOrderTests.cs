using Longere.Api.Services.Bookings;
using Longere.Api.Services.Paniers;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public sealed class BasketOrderTests
{
    [Fact]
    public async Task Amount_comes_from_the_content_options_included()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();

        // Galettes 21 € + andouille 2 € = 23 € × 2, caramel 6.50 €.
        Assert.Equal(5250, order.MontantCentimes);
        Assert.Equal(BookingStatus.EnAttentePaiement, order.Statut);
        Assert.Equal(BookingType.Panier, order.Type);
        Assert.Equal(3, order.Quantite);
        Assert.Equal([2300L, 650L], order.Options.Select(l => l.PrixUnitaireCentimes));
        Assert.Equal("Galettes, lot de 6 (Andouille)", order.Options[0].Libelle);

        var checkout = Assert.Single(app.Gateway.Requests);
        Assert.Equal(5250, checkout.Lignes.Sum(l => l.PrixUnitaireCentimes * l.Quantite));
        Assert.Equal(order.Id, checkout.BookingId);
        Assert.Equal("demo", checkout.TenantId);
        Assert.Equal($"https://site.example/merci?ref={order.Id}", checkout.SuccessUrl);
        Assert.Equal("https://site.example/paniers/panier", checkout.CancelUrl);
        Assert.Equal(app.Clock.GetUtcNow().AddMinutes(30), checkout.ExpiresAt);
        Assert.Equal("cs_test_1", order.StripeSessionId);
        Assert.Empty(app.Mail.Sent); // nothing is confirmed before the webhook
    }

    [Fact]
    public async Task English_checkout_uses_english_labels_and_urls()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync(TestApp.BasketRequest(langue: "en"));
        var checkout = Assert.Single(app.Gateway.Requests);
        Assert.Equal("Galettes, pack of 6 (Andouille)", checkout.Lignes[0].Libelle);
        Assert.Equal("en", checkout.Langue);
        Assert.Equal($"https://site.example/en/thank-you?ref={order.Id}", checkout.SuccessUrl);
        Assert.Equal("Galettes, lot de 6 (Andouille)", order.Options[0].Libelle); // stored in French for the merchant
    }

    [Fact]
    public async Task Order_after_the_deadline_is_refused()
    {
        var app = new TestApp();
        app.SetParis(2026, 12, 10, 18, 1); // Thursday 18:01: Friday 17:00 needed an order before Thursday 18:00
        var request = TestApp.BasketRequest(heure: "17:00");
        Assert.True(app.Baskets.Validate(request).IsValid);

        var result = await app.Baskets.CreateAsync(request, CancellationToken.None);

        var late = Assert.IsType<BasketOrderResult.TooLate>(result);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.Zero), late.Deadline);
        Assert.Empty(app.Gateway.Requests);
        Assert.Empty(await app.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None));
    }

    [Fact]
    public async Task Order_just_before_the_deadline_is_accepted()
    {
        var app = new TestApp();
        app.SetParis(2026, 12, 10, 17, 59);
        await app.CreateBasketAsync(TestApp.BasketRequest(heure: "17:00"));
    }

    [Fact]
    public async Task Pickup_slot_is_full_after_its_capacity()
    {
        var app = new TestApp(pickupCapacity: 2);
        await app.CreateBasketAsync();
        await app.CreateBasketAsync();
        Assert.IsType<BasketOrderResult.Full>(await app.Baskets.CreateAsync(TestApp.BasketRequest(), CancellationToken.None));

        var friday = (await app.Baskets.AvailabilityAsync(CancellationToken.None)).Jours.Single(d => d.Date == "2026-12-11");
        Assert.Equal(0, friday.Creneaux.Single(c => c.Heure == "17:30").Restant);
        Assert.Equal(2, friday.Creneaux.Single(c => c.Heure == "18:00").Restant);
    }

    [Fact]
    public async Task Stripe_failure_expires_the_order_and_frees_the_slot()
    {
        var app = new TestApp(pickupCapacity: 1);
        app.Gateway.Fail = true;
        Assert.IsType<BasketOrderResult.PaymentFailed>(await app.Baskets.CreateAsync(TestApp.BasketRequest(), CancellationToken.None));

        var stored = Assert.Single(await app.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None));
        Assert.Equal(BookingStatus.Expiree, stored.Statut);
        app.Gateway.Fail = false;
        await app.CreateBasketAsync(); // the only place is free again
    }

    [Theory]
    [InlineData("inconnu", 1, null, "lignes[0].produit")]
    [InlineData("galettes", 1, null, "lignes[0].option")] // option required
    [InlineData("galettes", 1, 3, "lignes[0].option")] // out of range
    [InlineData("galettes", 1, 2, "lignes[0].option")] // sold out (epuise)
    [InlineData("caramel", 1, 0, "lignes[0].option")] // no option on this product
    [InlineData("caramel", 0, null, "lignes[0].quantite")]
    [InlineData("caramel", 10, null, "lignes[0].quantite")]
    public void Invalid_lines_are_rejected(string produit, int quantite, int? option, string field)
    {
        var app = new TestApp();
        var request = new BasketOrderRequest
        {
            Lignes = [new BasketLineRequest { Produit = produit, Quantite = quantite, Option = option }],
            Date = "2026-12-11",
            Heure = "17:30",
            Nom = "Claire",
            Telephone = "0600000000",
            Email = "c@example.test",
            Langue = "fr",
        };
        Assert.Contains(field, app.Baskets.Validate(request).Errors.Keys);
    }

    [Theory]
    [InlineData("2026-12-10", "17:30")] // Thursday: no pickup
    [InlineData("2026-12-11", "19:00")] // end of pickup, not a slot start
    [InlineData("2026-12-25", "17:30")] // closed
    [InlineData("2026-12-04", "17:30")] // past
    public void Pickup_must_be_an_upcoming_slot(string date, string heure)
    {
        var app = new TestApp();
        Assert.Contains("heure", app.Baskets.Validate(TestApp.BasketRequest(date, heure)).Errors.Keys);
    }

    [Fact]
    public void Empty_basket_is_rejected()
    {
        var app = new TestApp();
        var request = new BasketOrderRequest { Lignes = [], Date = "2026-12-11", Heure = "17:30", Nom = "C", Telephone = "0600000000", Email = "c@example.test", Langue = "fr" };
        Assert.Contains("lignes", app.Baskets.Validate(request).Errors.Keys);
    }

    [Fact]
    public async Task Honeypot_stores_nothing()
    {
        var app = new TestApp();
        var request = new BasketOrderRequest
        {
            Lignes = TestApp.BasketRequest().Lignes,
            Date = "2026-12-11",
            Heure = "17:30",
            Nom = "Bot",
            Telephone = "0600000000",
            Email = "bot@example.test",
            Langue = "fr",
            Website = "http://spam.example",
        };
        Assert.IsType<BasketOrderResult.Ignored>(await app.Baskets.CreateAsync(request, CancellationToken.None));
        Assert.Empty(app.Gateway.Requests);
    }

    [Fact]
    public async Task Order_is_kept_90_days_after_pickup()
    {
        var app = new TestApp();
        var order = await app.CreateBasketAsync();
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 16, 30, 0, TimeSpan.Zero), order.Debut); // 17:30 Paris
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 17, 0, 0, TimeSpan.Zero), order.Fin);
        Assert.Equal((int)(order.Fin.AddDays(90) - app.Clock.GetUtcNow()).TotalSeconds, order.Ttl);
    }
}
