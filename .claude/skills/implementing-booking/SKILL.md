---
name: implementing-booking
description: Règles et étapes pour les réservations (tables avec créneaux et capacité, chambres avec nuits et acompte, places pour un événement) et leur validation par le commerçant. À utiliser pour toute fonctionnalité de réservation ou de disponibilité.
---

# Implémenter une réservation

Rester simple : un petit commerce n'a pas besoin d'un Zenchef. La validation manuelle par le patron est la norme.

## Workflow

```
- [ ] 1. Choisir le type : table, chambre ou événement (voir règles ci-dessous)
- [ ] 2. Lire la config de disponibilité dans le contenu (horaires, capacité, fermetures)
- [ ] 3. Écrire les tests des règles métier d'abord (skill creating-api-endpoint)
- [ ] 4. Route publique de demande + route admin de changement de statut
- [ ] 5. Mail Brevo à chaque changement de statut (client) et à chaque demande (patron)
- [ ] 6. Page /admin : liste du jour, boutons Accepter / Refuser, lisible sur téléphone
- [ ] 7. Lancer le skill verifying-changes, avec un scénario de surréservation
```

## Statuts

`demandee` → `confirmee` | `refusee` ; `confirmee` → `annulee`.
Chambre avec acompte : `en_attente_paiement` → `confirmee` (par le webhook Stripe uniquement).

## Règles par type

**Table**
- Créneaux par service (midi, soir) depuis `horaires.yml`, pas de 15 ou 30 minutes.
- Capacité par créneau en couverts. Vérifier la capacité restante au moment d'écrire, côté serveur.
- Fermetures exceptionnelles et jours de fermeture hebdomadaire respectés.

**Chambre**
- Une réservation occupe les nuits `[arrivée, départ[` : le jour du départ est libre pour une arrivée.
- Refuser tout chevauchement avec une réservation confirmée, en attente de paiement ou une date bloquée.
- Acompte = pourcentage du contenu, calculé côté serveur.
- Flux iCal en lecture par chambre (`/api/chambres/{id}/calendar.ics`) pour Booking et Airbnb.

**Événement**
- Nombre de places fixe. Même logique de capacité que la table.

## Cas limites à tester

- Deux demandes simultanées pour la dernière place
- Changement d'heure (fuseau Europe/Paris, dates stockées en UTC)
- Réservation le jour même après la fin du service
- Séjour d'une nuit, séjour à cheval sur deux mois
