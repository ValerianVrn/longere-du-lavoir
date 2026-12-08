---
name: creating-api-endpoint
description: Crée une route d'API Azure Functions en C# (.NET 10, modèle isolé) avec validation, service métier testable, accès Cosmos DB filtré par tenantId et tests xUnit. À utiliser pour toute nouvelle route /api/*.
---

# Créer une route d'API

## Workflow

```
- [ ] 1. Route, méthode, entrée, sortie, erreurs, rôle : reprendre la table API du spec
- [ ] 2. DTO d'entrée avec validation (DataAnnotations ou FluentValidation)
- [ ] 3. Service métier dans api/Services, sans dépendance à Azure Functions
- [ ] 4. Tests xUnit du service AVANT la fonction (règles métier, cas limites)
- [ ] 5. Fonction HTTP fine dans api/Functions : valider, appeler le service, mapper la réponse
- [ ] 6. Si route admin : ajouter la règle de rôle dans staticwebapp.config.json
- [ ] 7. Lancer le skill verifying-changes
```

## Squelette

```csharp
public sealed class CreateReservation(IReservationService service, ITenantContext tenant)
{
    [Function(nameof(CreateReservation))]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reservations")] HttpRequest req,
        CancellationToken ct)
    {
        var input = await req.ReadFromJsonAsync<CreateReservationRequest>(ct);
        if (input is null || !input.IsValid(out var errors))
            return new BadRequestObjectResult(new ValidationProblemDetails(errors));

        var result = await service.CreateAsync(tenant.Id, input, ct);
        return result.Match<IActionResult>(
            ok => new CreatedResult($"/api/reservations/{ok.Id}", ok),
            conflict => new ConflictObjectResult(new ProblemDetails { Title = conflict.Message }));
    }
}
```

## Règles

- Tout document Cosmos a `tenantId` comme clé de partition. Toute requête filtre sur `tenantId`. Un test le vérifie.
- Ne jamais faire confiance au client pour un prix, une capacité ou un statut : recalculer côté serveur.
- Erreurs au format `ProblemDetails`. Pas de stack trace dans la réponse.
- Secrets via `IConfiguration` uniquement. Rien dans le code, rien dans Git.
- Requêtes Cosmos ciblées (clé de partition + id) pour rester sous 1 000 RU/s.
- Données personnelles : ne pas les journaliser.
