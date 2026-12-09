# La Longère du Lavoir

Fictional demo website for a restaurant with guest rooms and takeaway baskets in an invented Breton village. It shows local businesses table booking, room booking with a Stripe deposit, takeaway orders and a small admin page. The same code becomes a real client's site through configuration only, on Azure Static Web Apps Free (€0 hosting).

All names, addresses, photos and reviews on the site are fictional.

## Status

Lots 1–4 are in place: skeleton (Astro, Functions, tests, SWA CLI), the bilingual showcase site with the group quote form, the Pages CMS configuration, and table booking with the merchant's admin page (`/admin`). See `intent.md` (goals and constraints), `spec.md` (requirements, data model, API, delivery lots) and `design/` (validated mockup).

## Stack

- Site: Astro (static), Tailwind CSS, content edited with Pages CMS
- API: Azure Functions, C# .NET 10 isolated (managed API of the Static Web App)
- Data: Azure Cosmos DB free tier
- Payments: Stripe Checkout; emails: Brevo

## Build, run, test

Prerequisites: .NET 10 SDK, Node 22.23.4 or later, Azure Functions Core Tools v4.

```bash
cp api/local.settings.example.json api/local.settings.json   # once; holds TENANT_ID and, later, secrets
npm ci && (cd web && npm ci)                                  # once
dotnet build api && dotnet test api.Tests                     # API
cd web && npm run build                                       # site (astro check + build)
npm run dev                                                   # swa start: site + API on http://localhost:4280
curl -s http://localhost:4280/api/health                      # {"status":"ok","tenant":"demo"}
```

Tests use Microsoft.Testing.Platform (opted in by `global.json`): filter with `dotnet test api.Tests --filter-method "*Name*"`.

App settings (see `api/local.settings.example.json`): `TENANT_ID`, `BREVO_API_KEY` (empty = emails skipped), `MAIL_FROM`, `MAIL_FROM_NAME`, `MERCHANT_EMAIL`, `SITE_URL`, `DEMO_MODE` (`true` enables the demo reset button and seeds sample requests), `COSMOS_CONNECTION_STRING` (empty = in-memory store, data lost on restart), `COSMOS_DATABASE`, `COSMOS_GATEWAY_MODE` (`true` for the emulator).

The admin page `/admin` needs the SWA `admin` role. Locally, the SWA CLI login page (`/.auth/login/github`) lets you type any user and add the role `admin`. Admin API routes live under `/api/gestion/*` because the Functions host reserves the `admin` prefix.

Secrets go in `api/local.settings.json` (gitignored); never commit them. The API refuses to start without `TENANT_ID`.

## Contributing

Branch from `develop` (`feature/<topic>`, `fix/<topic>`), open a PR into `develop`. CI (`build` job) runs on every PR to `develop` and `main`.
