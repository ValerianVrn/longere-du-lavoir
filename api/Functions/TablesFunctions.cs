using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Tables;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class TablesFunctions(TableBookingService service, AdminService admin, RateLimiter limiter)
{
    [Function("TablesAvailability")]
    public async Task<IActionResult> Availability(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "disponibilites/tables")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.QueryDate(req, "date") is not { } date)
        {
            return Http.Invalid(new Dictionary<string, string[]> { ["date"] = ["Date au format AAAA-MM-JJ."] });
        }

        return new OkObjectResult(await service.AvailabilityAsync(date, ct));
    }

    [Function("CreateTableBooking")]
    public async Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reservations/tables")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await Http.ReadJsonAsync<TableBookingRequest>(req, ct);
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

        await admin.PurgeOldNotesAsync(ct);
        return await service.CreateAsync(input, ct) switch
        {
            TableBookingResult.Created c => new CreatedResult($"/api/reservations/{c.Booking.Id}", new { id = c.Booking.Id, statut = c.Booking.Statut }),
            TableBookingResult.Ignored i => new CreatedResult($"/api/reservations/{i.FakeId}", new { id = i.FakeId, statut = "demandee" }),
            _ => Http.Problem(409, "Ce créneau vient d'être complet. Choisissez-en un autre."),
        };
    }
}
