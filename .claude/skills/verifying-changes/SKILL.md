---
name: verifying-changes
description: Boucle de vérification à exécuter avant de déclarer une tâche terminée dans ce dépôt (build Astro, tests .NET, démarrage swa et appels réels). À utiliser après toute modification de code, avant un commit ou une pull request.
---

# Vérifier un changement

Ne jamais dire « c'est fait » sans montrer la sortie de ces commandes.

## Boucle

```
- [ ] 1. API : dotnet build api && dotnet test api.Tests
- [ ] 2. Site : cd web && npm run build (zéro erreur TypeScript, zéro avertissement de contenu)
- [ ] 3. Démarrer : swa start (site + API sur http://localhost:4280)
- [ ] 4. Appeler pour de vrai chaque route touchée (curl ou navigateur) et montrer la réponse
- [ ] 5. Si l'interface a changé : capture d'écran en largeur mobile (390 px)
- [ ] 6. Si une étape échoue : corriger, puis reprendre à l'étape qui a échoué
```

Ne relancer que ce qui a échoué pendant les corrections. Relancer toute la boucle une fois à la fin.

## Exemples d'appels

```bash
curl -s http://localhost:4280/api/health
curl -s -X POST http://localhost:4280/api/reservations \
  -H "Content-Type: application/json" \
  -d '{"date":"2026-12-20","creneau":"19:30","couverts":4,"nom":"Test","telephone":"0600000000","email":"test@example.com"}'
```

## Stripe en local

```bash
stripe listen --forward-to localhost:7071/api/stripe/webhook
stripe trigger checkout.session.completed
```

## Rapport attendu

Terminer par un court bloc : commandes lancées, résultat (OK / échec), ce qui n'a pas pu être vérifié et pourquoi.
