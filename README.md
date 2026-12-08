# La Longère du Lavoir

Fictional demo website for a restaurant with guest rooms and takeaway baskets in an invented Breton village. It shows local businesses table booking, room booking with a Stripe deposit, takeaway orders and a small admin page. The same code becomes a real client's site through configuration only, on Azure Static Web Apps Free (€0 hosting).

All names, addresses, photos and reviews on the site are fictional.

## Status

Specification stage: no code yet. See `intent.md` (goals and constraints), `spec.md` (requirements, data model, API, delivery lots) and `design/` (validated mockup).

## Stack

- Site: Astro (static), Tailwind CSS, content edited with Pages CMS
- API: Azure Functions, C# .NET 10 isolated (managed API of the Static Web App)
- Data: Azure Cosmos DB free tier
- Payments: Stripe Checkout; emails: Brevo

## Build, run, test

Available once lot 1 (project skeleton) is done:

```bash
dotnet build api && dotnet test api.Tests   # API
cd web && npm ci && npm run build            # site
swa start                                     # site + API on http://localhost:4280
```

Secrets go in `api/local.settings.json` (gitignored); never commit them.

## Contributing

Branch from `develop` (`feature/<topic>`, `fix/<topic>`), open a PR into `develop`. CI (`build` job) runs on every PR to `develop` and `main`.
