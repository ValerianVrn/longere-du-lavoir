using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed record StatusRequest(string? Statut);

public sealed class AdminFunctions(AdminService admin, DemoService demo, TimeProvider clock)
{
    [Function("AdminDemandes")]
    public async Task<IActionResult> Demandes(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "gestion/demandes")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        // New admin (backlog H): ?periode=jour|demain|7j|30j&type=table|chambre|panier|evenement|devis. Without periode: one day (?date=).
        if (req.Query.ContainsKey("periode") || req.Query.ContainsKey("type"))
        {
            var period = AdminPeriod.Parse(req.Query["periode"].FirstOrDefault() ?? "jour");
            var type = req.Query["type"].FirstOrDefault() is { Length: > 0 } t ? t : null;
            var errors = new Dictionary<string, string[]>();
            if (period is null)
            {
                errors["periode"] = ["jour, demain, 7j ou 30j."];
            }

            if (!AdminService.IsRequestType(type))
            {
                errors["type"] = ["table, chambre, panier, evenement ou devis."];
            }

            return errors.Count > 0 ? Http.Invalid(errors) : new OkObjectResult(await admin.OverviewAsync(period!.Value, type, ct));
        }

        var date = req.Query.ContainsKey("date") ? Http.QueryDate(req, "date") : ParisTime.Today(clock);
        if (date is null)
        {
            return Http.Invalid(new Dictionary<string, string[]> { ["date"] = ["Date au format AAAA-MM-JJ."] });
        }

        return new OkObjectResult(await admin.DayAsync(date.Value, ct));
    }

    [Function("AdminDevis")]
    public async Task<IActionResult> Devis(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "gestion/devis")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        return new OkObjectResult(await admin.QuotesAsync(ct));
    }

    [Function("AdminStatut")]
    public async Task<IActionResult> Statut(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "gestion/demandes/{id}/statut")] HttpRequest req,
        string id,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out var principal) is { } denied)
        {
            return denied;
        }

        var input = await Http.ReadJsonAsync<StatusRequest>(req, ct);
        if (input?.Statut is not { } statut)
        {
            return Http.Invalid(new Dictionary<string, string[]> { ["statut"] = ["Champ obligatoire."] });
        }

        try
        {
            return await admin.ChangeStatusAsync(id, statut, $"admin:{principal!.UserDetails}", ct) switch
            {
                StatusChangeResult.Changed c => new OkObjectResult(new { id = c.Booking.Id, statut = c.Booking.Statut }),
                StatusChangeResult.NotFound => Http.Problem(404, "Demande introuvable"),
                StatusChangeResult.InvalidTransition t => Http.Problem(400, $"Passage de « {t.From} » à « {t.To} » impossible"),
                _ => Http.Problem(500, "Erreur"),
            };
        }
        catch (ConcurrencyException)
        {
            return Http.Problem(409, "La demande a changé entre-temps : rechargez la page.");
        }
    }

    [Function("AdminDemoReset")]
    public async Task<IActionResult> DemoReset(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "gestion/demo/reset")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        if (!demo.Enabled)
        {
            return Http.Problem(403, "Réinitialisation réservée au site de démonstration");
        }

        await demo.ResetAsync(ct);
        return new NoContentResult();
    }
}
