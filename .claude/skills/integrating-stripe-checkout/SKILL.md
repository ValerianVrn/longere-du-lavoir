---
name: integrating-stripe-checkout
description: Ajoute un paiement ou un acompte via Stripe Checkout avec confirmation par webhook signé et idempotent. À utiliser pour les acomptes de chambres, les paniers à emporter, les bons cadeaux ou la billetterie.
---

# Intégrer Stripe Checkout

Aucune donnée de carte ne passe par notre code. On ne stocke que l'id de session Stripe et le statut.

## Workflow

```
- [ ] 1. Calculer le montant côté serveur depuis le contenu (jamais depuis la requête)
- [ ] 2. Créer la réservation ou la commande en statut en_attente_paiement
- [ ] 3. Créer la session Checkout (Stripe.net) avec metadata tenantId + id interne
- [ ] 4. Rediriger le client vers session.Url
- [ ] 5. Webhook /api/stripe/webhook : vérifier la signature, traiter checkout.session.completed
- [ ] 6. Confirmer de façon idempotente (si déjà confirmée, ne rien refaire)
- [ ] 7. Mail de confirmation au client et au commerçant
- [ ] 8. Tester en local avec stripe listen puis le skill verifying-changes
```

## Création de session

```csharp
var options = new SessionCreateOptions
{
    Mode = "payment",
    Locale = culture == "en" ? "en" : "fr",
    SuccessUrl = $"{baseUrl}/{lang}/merci?ref={reservation.Id}",
    CancelUrl = $"{baseUrl}/{lang}/chambres",
    LineItems = [ new() {
        Quantity = 1,
        PriceData = new() {
            Currency = "eur",
            UnitAmount = (long)Math.Round(acompte * 100m),
            ProductData = new() { Name = libelle }
        }
    }],
    Metadata = new() { ["tenantId"] = tenantId, ["reservationId"] = reservation.Id },
    ExpiresAt = DateTime.UtcNow.AddMinutes(30)
};
```

## Règles

- La page de succès ne confirme rien : seul le webhook fait foi.
- Vérifier la signature avec `EventUtility.ConstructEvent` et le secret de webhook. Sinon, 400.
- Traiter aussi `checkout.session.expired` : libérer les dates ou les places.
- Montants en centimes (`long`), calculs en `decimal`.
- Clés en mode test pour la démo. Clés live uniquement dans les paramètres Azure du client.
- Rappeler au commerçant que les CGV sont obligatoires dès qu'il y a paiement.
