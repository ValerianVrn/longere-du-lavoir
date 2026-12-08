using Longere.Api.Services.Devis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

public sealed class DevisFunction(DevisService service)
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

        // Honeypot hits get the same 202 so bots learn nothing.
        await service.SendAsync(input, ct);
        return new AcceptedResult();
    }
}
