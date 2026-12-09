using System.Globalization;
using Longere.Api.Services;
using Longere.Api.Services.Paniers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class PaniersFunctions(BasketOrderService service, RateLimiter limiter)
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    [Function("BasketAvailability")]
    public async Task<IActionResult> Availability(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "disponibilites/paniers")] HttpRequest req,
        CancellationToken ct) =>
        new OkObjectResult(await service.AvailabilityAsync(ct));

    [Function("CreateBasketOrder")]
    public async Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "commandes/paniers")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await Http.ReadJsonAsync<BasketOrderRequest>(req, ct);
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
            BasketOrderResult.Created c => new CreatedResult($"/api/suivi/{c.Booking.Id}", new { id = c.Booking.Id, url = c.Url }),
            BasketOrderResult.Ignored i => new CreatedResult($"/api/suivi/{i.FakeId}", new { id = i.FakeId, url = i.Url }),
            BasketOrderResult.TooLate t => Http.Problem(409, $"Trop tard pour ce créneau : commande possible jusqu'au {ParisTime.ToParis(t.Deadline).ToString("dddd d MMMM 'à' H' h 'mm", Fr).Replace(" h 00", " h", StringComparison.Ordinal)}. Choisissez un créneau plus tard."),
            BasketOrderResult.Full => Http.Problem(409, "Ce créneau de retrait vient d'être complet. Choisissez-en un autre."),
            _ => Http.Problem(502, "Le paiement en ligne est indisponible pour le moment. Réessayez dans quelques minutes ou appelez-nous."),
        };
    }
}
