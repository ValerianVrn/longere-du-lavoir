using Longere.Api.Services;
using Longere.Api.Services.Evenements;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class EvenementsFunctions(EventBookingService service, RateLimiter limiter)
{
    [Function("EventAvailability")]
    public async Task<IActionResult> Availability(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "disponibilites/evenements")] HttpRequest req,
        CancellationToken ct) =>
        new OkObjectResult(await service.AvailabilityAsync(ct));

    [Function("CreateEventBooking")]
    public async Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reservations/evenements")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await Http.ReadJsonAsync<EventBookingRequest>(req, ct);
        if (input is null)
        {
            return Http.MalformedBody();
        }

        var validation = service.Validate(input);
        if (!validation.IsValid)
        {
            return Http.Invalid(validation.Errors);
        }

        if (!await limiter.AllowAsync(Http.ClientIp(req), ct))
        {
            return Http.TooManyRequests();
        }

        return await service.CreateAsync(input, ct) switch
        {
            EventBookingResult.Created c => new CreatedResult($"/api/suivi/{c.Booking.Id}", new { id = c.Booking.Id, statut = c.Booking.Statut, url = c.Url }),
            EventBookingResult.Ignored i => new CreatedResult($"/api/suivi/{i.FakeId}", new { id = i.FakeId, statut = "demandee", url = (string?)null }),
            EventBookingResult.Full => Http.Problem(409, "Il ne reste plus assez de places pour cette soirée."),
            _ => Http.Problem(502, "Le paiement en ligne est indisponible pour le moment. Réessayez dans quelques minutes ou appelez-nous."),
        };
    }
}
