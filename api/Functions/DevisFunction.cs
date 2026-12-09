using Longere.Api.Services;
using Longere.Api.Services.Devis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class DevisFunction(DevisService service, RateLimiter limiter)
{
    [Function("Devis")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "devis")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await Http.ReadJsonAsync<DevisRequest>(req, ct);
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

        // Honeypot hits get the same 202 so bots learn nothing.
        await service.SendAsync(input, ct);
        return new AcceptedResult();
    }
}
