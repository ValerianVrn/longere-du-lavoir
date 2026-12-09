using Longere.Api.Services.Bookings;
using Longere.Api.Services.Evenements;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public sealed class EventBookingTests
{
    [Fact]
    public async Task Free_event_is_a_request_for_the_merchant()
    {
        var app = new TestApp();
        var result = await app.Events.CreateAsync(TestApp.EventRequest("fest-noz", 4), CancellationToken.None);

        var created = Assert.IsType<EventBookingResult.Created>(result);
        Assert.Null(created.Url);
        Assert.Equal(BookingStatus.Demandee, created.Booking.Statut);
        Assert.Equal(0, created.Booking.MontantCentimes);
        Assert.Empty(app.Gateway.Requests);
        Assert.Equal(2, app.Mail.Sent.Count); // "demande reçue" + merchant
        Assert.Contains(app.Mail.Sent, m => m.Subject.StartsWith("Nouvelle demande pour une soirée", StringComparison.Ordinal));

        // A3: the merchant accepts it like a table.
        var changed = await app.Admin.ChangeStatusAsync(created.Booking.Id, BookingStatus.Confirmee, "patron", CancellationToken.None);
        Assert.IsType<Longere.Api.Services.Admin.StatusChangeResult.Changed>(changed);
    }

    [Fact]
    public async Task Paid_event_goes_to_checkout_with_the_server_price()
    {
        var app = new TestApp();
        var result = await app.Events.CreateAsync(TestApp.EventRequest("contes", 3), CancellationToken.None);

        var created = Assert.IsType<EventBookingResult.Created>(result);
        Assert.Equal("https://checkout.stripe.test/cs_test_1", created.Url);
        Assert.Equal(BookingStatus.EnAttentePaiement, created.Booking.Statut);
        Assert.Equal(5400, created.Booking.MontantCentimes); // 18 € × 3
        var line = Assert.Single(Assert.Single(app.Gateway.Requests).Lignes);
        Assert.Equal((1800L, 3), (line.PrixUnitaireCentimes, line.Quantite));
        Assert.Equal("https://site.example/agenda", app.Gateway.Requests[0].CancelUrl);
        Assert.Empty(app.Mail.Sent);
    }

    [Fact]
    public async Task Seats_run_out()
    {
        var app = new TestApp(); // "contes" has 5 seats
        Assert.IsType<EventBookingResult.Created>(await app.Events.CreateAsync(TestApp.EventRequest("contes", 3), CancellationToken.None));
        Assert.IsType<EventBookingResult.Full>(await app.Events.CreateAsync(TestApp.EventRequest("contes", 3), CancellationToken.None));
        Assert.IsType<EventBookingResult.Created>(await app.Events.CreateAsync(TestApp.EventRequest("contes", 2), CancellationToken.None));

        var availability = await app.Events.AvailabilityAsync(CancellationToken.None);
        Assert.Equal(0, availability.Single(a => a.Id == "contes").Restant);
        Assert.Equal(40, availability.Single(a => a.Id == "fest-noz").Restant);
    }

    [Fact]
    public async Task Past_events_cannot_be_booked()
    {
        var app = new TestApp();
        app.SetParis(2026, 12, 18, 19, 31); // "contes" started at 19:30
        Assert.Contains("evenement", app.Events.Validate(TestApp.EventRequest("contes")).Errors.Keys);
        Assert.DoesNotContain(await app.Events.AvailabilityAsync(CancellationToken.None), a => a.Id == "contes");
    }

    [Theory]
    [InlineData("inconnu", 2, "evenement")]
    [InlineData("contes", 0, "places")]
    [InlineData("contes", 11, "places")]
    public void Invalid_requests_are_rejected(string evenement, int places, string field)
    {
        var app = new TestApp();
        Assert.Contains(field, app.Events.Validate(TestApp.EventRequest(evenement, places)).Errors.Keys);
    }

    [Fact]
    public async Task Refusing_a_free_request_gives_the_seats_back()
    {
        var app = new TestApp();
        var b = Assert.IsType<EventBookingResult.Created>(await app.Events.CreateAsync(TestApp.EventRequest("fest-noz", 10), CancellationToken.None)).Booking;
        await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Refusee, "patron", CancellationToken.None);
        Assert.Equal(40, (await app.Events.AvailabilityAsync(CancellationToken.None)).Single(a => a.Id == "fest-noz").Restant);
    }
}
