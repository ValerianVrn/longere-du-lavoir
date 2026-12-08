using Longere.Api.Services;
using Longere.Api.Services.Chambres;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed record BlockRequest(string? Debut, string? Fin);

/// <summary>Room blocks (A4) under /api/gestion/* (admin role, re-checked here).</summary>
public sealed class AdminChambresFunctions(RoomCalendarService calendar, RoomNights rooms)
{
    /// <summary>A block can be longer than a stay (holidays, works).</summary>
    public const int MaxBlockNights = 120;

    [Function("AdminChambres")]
    public async Task<IActionResult> List(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "gestion/chambres")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        return new OkObjectResult(await calendar.RoomsAsync(ct));
    }

    [Function("AdminBlocage")]
    public async Task<IActionResult> Block(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "gestion/chambres/{id}/blocages")] HttpRequest req,
        string id,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out var principal) is { } denied)
        {
            return denied;
        }

        var input = await Http.ReadJsonAsync<BlockRequest>(req, ct);
        if (input is null)
        {
            return Http.MalformedBody();
        }

        var v = new Validation();
        var start = v.Date("debut", input.Debut);
        var end = v.Date("fin", input.Fin);
        if (start is { } s && end is { } e)
        {
            if (e <= s)
            {
                v.Add("fin", "La fin doit suivre le début.");
            }
            else if (s < rooms.Today || e.DayNumber - s.DayNumber > MaxBlockNights || s > rooms.Today.AddDays(RoomNights.MaxDaysAhead))
            {
                v.Add("debut", $"Dates à venir, {MaxBlockNights} nuits au plus.");
            }
        }

        if (!v.IsValid)
        {
            return Http.Invalid(v.Errors);
        }

        return await calendar.BlockAsync(id, start!.Value, end!.Value, "admin:" + principal!.UserDetails, ct) switch
        {
            BlockResult.Created c => new CreatedResult($"/api/gestion/chambres/{id}/blocages/{c.Block.Id}", new { id = c.Block.Id }),
            BlockResult.NotFound => Http.Problem(404, "Chambre inconnue"),
            _ => Http.Problem(409, "Une de ces nuits est déjà réservée ou bloquée."),
        };
    }
}
