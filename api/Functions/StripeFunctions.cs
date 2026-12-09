using Longere.Api.Services.Bookings;
using Longere.Api.Services.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Longere.Api.Functions;

public sealed class StripeFunctions(IPaymentEventParser parser, PaymentService payments, IBookingStore store, ILogger<StripeFunctions> logger)
{
    /// <summary>Stripe webhook: signature checked, idempotent. Any non-2xx answer makes Stripe retry.</summary>
    [Function("StripeWebhook")]
    public async Task<IActionResult> Webhook(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "stripe/webhook")] HttpRequest req,
        CancellationToken ct)
    {
        using var reader = new StreamReader(req.Body);
        var payload = await reader.ReadToEndAsync(ct);
        PaymentEvent e;
        try
        {
            e = parser.Parse(payload, req.Headers["Stripe-Signature"].ToString());
        }
        catch (InvalidSignatureException ex)
        {
            logger.LogWarning("Stripe webhook rejected: {Reason}", ex.Message);
            return Http.Problem(400, "Signature Stripe invalide");
        }

        try
        {
            var outcome = await payments.HandleAsync(e, ct);
            return new OkObjectResult(new { received = true, outcome = outcome.ToString() });
        }
        catch (ConcurrencyException)
        {
            return Http.Problem(409, "Modification concurrente, Stripe va réessayer");
        }
    }

    /// <summary>Status of an order or booking for the thank-you page: status and type only, no personal data.</summary>
    [Function("BookingStatus")]
    public async Task<IActionResult> Status(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "suivi/{id}")] HttpRequest req,
        string id,
        CancellationToken ct)
    {
        if (id.Length > 40 || await store.GetAsync(id, ct) is not { } b)
        {
            return Http.Problem(404, "Référence inconnue");
        }

        return new OkObjectResult(new { statut = b.Statut, type = b.Type });
    }
}
