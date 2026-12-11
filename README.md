# La Longère du Lavoir

Fictional demo website for a restaurant with guest rooms and takeaway baskets in an invented Breton village. It shows local businesses table booking, room booking with a Stripe deposit, takeaway orders and a small admin page. The same code becomes a real client's site through configuration only, on Azure Static Web Apps Free (€0 hosting).

All names, addresses, photos and reviews on the site are fictional.

## Status

Lots 1–7 are in place: skeleton (Astro, Functions, tests, SWA CLI), the bilingual showcase site with the group quote form, content schemas that describe the editor, table booking with the merchant's admin page (`/admin`), takeaway baskets and event seats paid through Stripe Checkout, and room booking with a 30 % deposit, merchant date blocks and an iCal feed per room, and legal pages, schema.org data, sitemap and security headers. See `intent.md` (goals and constraints), `spec.md` (requirements, data model, API, delivery lots) and `design/` (validated mockup).

## Stack

- Site: Astro (static), Tailwind CSS, content edited in the merchant area (`/admin`)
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

App settings (see `api/local.settings.example.json`): `TENANT_ID`, `BREVO_API_KEY` (empty = emails skipped), `MAIL_FROM`, `MAIL_FROM_NAME`, `MERCHANT_EMAIL`, `SITE_URL`, `DEMO_MODE` (`true` enables the demo reset button and seeds sample requests), `STRIPE_SECRET_KEY` (test key `sk_test_…`; empty = no Stripe call, the visitor goes straight to the thank-you page and the order stays awaiting payment), `STRIPE_WEBHOOK_SECRET` (`whsec_…`, checks webhook signatures; empty = every webhook is refused), `ICAL_SECRET` (any long random string; each room's iCal token is derived from it, changing it changes every feed URL; empty = feeds disabled), `COSMOS_CONNECTION_STRING` (empty = in-memory store, data lost on restart), `COSMOS_DATABASE`, `COSMOS_GATEWAY_MODE` (`true` for the emulator).

Payments locally, with Stripe test keys in `api/local.settings.json` and the [Stripe CLI](https://docs.stripe.com/stripe-cli):

```bash
stripe listen --forward-to localhost:7071/api/stripe/webhook   # prints the whsec_… to put in STRIPE_WEBHOOK_SECRET
stripe trigger checkout.session.completed
```

Pay on the Checkout page with the test card 4242 4242 4242 4242. Only the signed webhook confirms an order; the thank-you page only reads its status.

Security headers live in `staticwebapp.config.json` (`globalHeaders`); Astro adds a `<meta>` CSP with the hash of every inline script and style to each built page. The SWA CLI does not apply headers or `trailingSlash` when it proxies the Astro dev server: to check them, build the site and run `npx swa start web/dist --api-location api --swa-config-location .`.

The admin page `/admin` needs the SWA `admin` role. Locally, the SWA CLI login page (`/.auth/login/github`) lets you type any user and add the role `admin`. Admin API routes live under `/api/gestion/*` because the Functions host reserves the `admin` prefix. The **Contenu** tab edits the site's content and commits it to Git through a GitHub App; without the four `GITHUB_APP_ID`, `GITHUB_APP_PRIVATE_KEY`, `GITHUB_REPO`, `CONTENT_BRANCH` settings it only explains that editing isn't enabled (setup in [docs/deployment.md](docs/deployment.md)).

Secrets go in `api/local.settings.json` (gitignored); never commit them. The API refuses to start without `TENANT_ID`.

## Deployment

A dev environment runs on Azure Static Web Apps (Free) with a free-tier Cosmos DB database: every push to `develop` deploys it, and **Actions → Deploy dev → Run workflow** deploys any branch. Resources, settings, admin invitations and how to deploy from a machine: [docs/deployment.md](docs/deployment.md).

## Contributing

Branch from `develop` (`feature/<topic>`, `fix/<topic>`), open a PR into `develop`. CI (`build` job) runs on every PR to `develop` and `main`.
