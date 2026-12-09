using System.Globalization;
using System.Text;
using Longere.Api.Services;
using Longere.Api.Services.Chambres;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class ChambresFunctions(RoomBookingService service, RoomCalendarService calendar, RateLimiter limiter)
{
    [Function("RoomAvailability")]
    public async Task<IActionResult> Availability(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "disponibilites/chambres/{id}")] HttpRequest req,
        string id,
        CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(req.Query["mois"].ToString() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            return Http.Invalid(new Dictionary<string, string[]> { ["mois"] = ["Mois au format AAAA-MM."] });
        }

        return await service.MonthAsync(id, month.Year, month.Month, ct) is { } result
            ? new OkObjectResult(result)
            : Http.Problem(404, "Chambre inconnue");
    }

    [Function("CreateRoomBooking")]
    public async Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reservations/chambres")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await Http.ReadJsonAsync<RoomBookingRequest>(req, ct);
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
            RoomBookingResult.Created c => new CreatedResult($"/api/suivi/{c.Booking.Id}", new { id = c.Booking.Id, url = c.Url }),
            RoomBookingResult.Ignored i => new CreatedResult($"/api/suivi/{i.FakeId}", new { id = i.FakeId, url = i.Url }),
            RoomBookingResult.Overlap => Http.Problem(409, "Une de ces nuits vient d'être réservée. Choisissez d'autres dates."),
            _ => Http.Problem(502, "Le paiement en ligne est indisponible pour le moment. Réessayez dans quelques minutes ou appelez-nous."),
        };
    }

    /// <summary>Read-only iCal feed (T4) for Booking, Airbnb or Google Agenda. Wrong or missing token: 404, like an unknown room.</summary>
    [Function("RoomCalendar")]
    public async Task<IActionResult> Calendar(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "chambres/{id}/calendar.ics")] HttpRequest req,
        string id,
        CancellationToken ct)
    {
        if (!calendar.TokenMatches(id, req.Query["token"].ToString()) || await calendar.FeedAsync(id, ct) is not { } ics)
        {
            return Http.Problem(404, "Calendrier introuvable");
        }

        req.HttpContext.Response.Headers.CacheControl = "private, max-age=300";
        return new FileContentResult(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8")
        {
            FileDownloadName = $"chambre-{id}.ics",
        };
    }
}
