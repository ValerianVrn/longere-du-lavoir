# Deployment

## Dev environment

Live at <https://ambitious-cliff-0b114c403.4.azurestaticapps.net> (noindex). Created on 9 Dec 2026.

| Resource | Name | Group / region | Notes |
| --- | --- | --- | --- |
| Static Web App | `swa-longere-dev` | `rg-longere-dev`, westeurope | Free SKU, not linked to GitHub (deployed with its token) |
| Cosmos DB account | `cosmos-longere-2pnc` | `rg-longere-shared`, francecentral | Free tier (one per subscription), single region, total throughput capped at 1,000 RU/s |
| Cosmos database | `longere-dev` | in `cosmos-longere-2pnc` | 400 RU/s shared by `bookings` and `locks` (created by the app) |
| Budget | `longere-du-lavoir-cost-alert` | subscription, filtered on both groups | €1/month, emails the subscription Owner on any actual cost or a forecast over €1 |

Prod will get its own Static Web App and a `longere` database (400 RU/s) in the same Cosmos account: 800 of the 1,000 free RU/s.

### App settings (on `swa-longere-dev`)

`TENANT_ID=demo`, `DEMO_MODE=true`, `SITE_URL` (the dev URL), `MAIL_FROM`, `MAIL_FROM_NAME`, `MERCHANT_EMAIL` (`.invalid` placeholders), `COSMOS_CONNECTION_STRING`, `COSMOS_DATABASE=longere-dev`, `COSMOS_GATEWAY_MODE=false`, `ICAL_SECRET` (random).

Not set yet, so payments are offline (orders stay `en_attente_paiement`) and emails are only logged: `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`, `BREVO_API_KEY`. To add test keys, type them yourself (they must not go through a chat or a commit):

```bash
az staticwebapp appsettings set -n swa-longere-dev -g rg-longere-dev -o none   --setting-names STRIPE_SECRET_KEY=sk_test_... BREVO_API_KEY=xkeysib-...
```

The Stripe webhook for dev points at `https://<dev host>/api/stripe/webhook` (event `checkout.session.completed` and `checkout.session.expired`); its signing secret goes in `STRIPE_WEBHOOK_SECRET` the same way.

### Admin access

`/admin` needs the SWA `admin` role. Invite someone (link valid 24 h; they sign in with GitHub):

```bash
az staticwebapp users invite -n swa-longere-dev -g rg-longere-dev --authentication-provider GitHub   --user-details <github-login> --role admin --domain ambitious-cliff-0b114c403.4.azurestaticapps.net   --invitation-expiration-in-hours 24 --query invitationUrl -o tsv
```

## How it deploys

`.github/workflows/deploy-dev.yml` (GitHub environment `dev`, secret `AZURE_STATIC_WEB_APPS_API_TOKEN`, variable `DEV_URL`):

- every push to `develop` deploys;
- **Actions → Deploy dev → Run workflow** deploys any branch, tag or commit (`ref` input). The button exists once the workflow is on `develop`.

The workflow builds everything itself and uploads prebuilt output (no Oryx build): `dotnet publish api -c Release -o .deploy/api`, `npm run build` in `web/` (which also writes `web/dist/staticwebapp.config.json`: the repo-root config with the inline script and style hashes in the CSP header), then `node scripts/prepare-swa-dev.mjs`, which adds an `X-Robots-Tag: noindex` header and a `robots.txt` that disallows everything.

Deploying from a machine (what was done for the first deploy):

```bash
dotnet publish api -c Release -o .deploy/api
(cd web && npm ci && npm run build) && node scripts/prepare-swa-dev.mjs
npm ci   # SWA CLI
export SWA_CLI_DEPLOYMENT_TOKEN=$(az staticwebapp secrets list -n swa-longere-dev -g rg-longere-dev --query properties.apiKey -o tsv)
npx swa deploy web/dist --api-location .deploy/api --api-language dotnetisolated --api-version 10.0   --swa-config-location web/dist --env production --no-use-keychain
```

## Tear down

Deleting both groups removes everything (the Cosmos free tier becomes available again for the subscription); then delete the budget and the GitHub environment `dev`:

```bash
az group delete -n rg-longere-dev
az group delete -n rg-longere-shared   # also holds prod's database once prod exists
```
