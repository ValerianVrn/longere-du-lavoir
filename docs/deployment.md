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

`BREVO_API_KEY` is not set yet, so emails are only logged (subject only, no personal data).

#### Stripe sandbox (set up and tested on 9 Dec 2026, spec 15.6)

Dev payments go to a Stripe **sandbox** (test mode): no real card is charged.

1. In the Stripe dashboard, sandbox: **Developers → API keys → Create restricted key**, with only **Checkout Sessions: Write** (everything else "None"). The API only creates Checkout sessions; the webhook gives it everything else, so a leaked key can do nothing more.
2. **Developers → Webhooks → Add endpoint**: `https://<dev host>/api/stripe/webhook`, events `checkout.session.completed` and `checkout.session.expired` only. Copy its signing secret (`whsec_…`).
3. Put both in the SWA environment variables, typed by you (never in the repo, a chat or a commit):

```bash
az staticwebapp appsettings set -n swa-longere-dev -g rg-longere-dev -o none --setting-names STRIPE_SECRET_KEY=rk_test_... STRIPE_WEBHOOK_SECRET=whsec_...
```

Test card `4242 4242 4242 4242`, any future date and CVC. For a real client, the same steps in the client's own Stripe account in live mode (`rk_live_…`).

#### `ICAL_SECRET`

The key that signs the room calendar links (`/api/chambres/{id}/calendar.ics?token=…`, iCal export to Booking, Airbnb or Google Calendar). Each token is an HMAC of this secret, the tenant and the room: nothing is stored, so any random value works. Generate one per site:

```bash
openssl rand -base64 32
```

Set it once and keep it. **Changing it breaks every feed URL already given to Booking and Airbnb**: the merchant would have to copy the new links from `/admin` and paste them again on each platform.

### Admin access

`/admin` needs the SWA `admin` role. Invite someone (link valid 24 h; they sign in with GitHub):

```bash
az staticwebapp users invite -n swa-longere-dev -g rg-longere-dev --authentication-provider GitHub   --user-details <github-login> --role admin --domain ambitious-cliff-0b114c403.4.azurestaticapps.net   --invitation-expiration-in-hours 24 --query invitationUrl -o tsv
```

#### Content editing (GitHub App, ADR 0007)

The **Contenu** tab of `/admin` commits content to Git through a GitHub App. Until the four settings below are set, the tab explains that editing isn't enabled yet and the API answers `{"actif": false}` (503 on writes): nothing breaks.

1. **Create the app** (GitHub → Settings → Developer settings → GitHub Apps → New GitHub App, under the account that owns the client repos): any name and homepage URL, **Webhook: uncheck Active** (no webhook). Repository permissions: **Contents: Read and write**, **Actions: Read-only**, **Metadata: Read-only** (mandatory). Nothing else. "Where can this app be installed": only this account. One app can serve every client repo of that account.
2. **Generate a private key** (app page → Private keys) and note the **App ID**. The `.pem` file is a secret: keep it in your password manager, never in a repo.
3. **Install the app** (app page → Install App) on **only the client's repository**.
4. **Let it push to the content branch.** The branch is protected (PR + `build` check): add the app to the bypass list. With a ruleset: Settings → Rules → the ruleset of that branch → **Bypass list → Add bypass → Apps** → the app, "Always allow". With classic branch protection: tick "Allow specified actors to bypass required pull requests" and add the app. A content commit is a push to that branch, so the deploy workflow runs and publishes it in about 2 minutes.
5. **Set the settings** on the Static Web App:

```bash
az staticwebapp appsettings set -n swa-longere-dev -g rg-longere-dev -o none --setting-names GITHUB_APP_ID=123456 GITHUB_REPO=owner/repo CONTENT_BRANCH=develop "GITHUB_APP_PRIVATE_KEY=$(cat app.private-key.pem)"
```

`CONTENT_BRANCH` is the branch the site deploys from (`develop` here, `main` for a client's production site). The key can also be pasted on one line with `\n` for the line breaks. The API asks GitHub for an installation token scoped to `GITHUB_REPO` with only Contents write and Actions read, caches it until 5 minutes before it expires, and commits with the Git Data API: one commit per publication, refused with "Modifié entre-temps" (409) when the file changed since the merchant opened it.

Rotating the key: generate a new one, update `GITHUB_APP_PRIVATE_KEY`, then delete the old key on the app page.

## How it deploys

`.github/workflows/deploy-dev.yml` (GitHub environment `dev`, secret `AZURE_STATIC_WEB_APPS_API_TOKEN`, variable `DEV_URL`):

- every push to `develop` deploys;
- **Actions → Deploy dev → Run workflow** deploys any branch, tag or commit (`ref` input). The button exists once the workflow is on `develop`.

The workflow builds everything itself and uploads prebuilt output (no Oryx build): `dotnet publish api -c Release -o .deploy/api`, `npm run build` in `web/` (which also writes `web/dist/staticwebapp.config.json`: the repo-root config with the inline script and style hashes in the CSP header), then `node scripts/prepare-swa-dev.mjs`, which adds an `X-Robots-Tag: noindex` header. `robots.txt` stays the site's own: disallowing everything would hide that header from search engines and block link previews (LinkedIn).

`SITE_URL` in the build step (from `DEV_URL`) sets the public address in canonical links, Open Graph tags, JSON-LD and the sitemap; without it, the build uses `url` in `web/site.config.ts`. LinkedIn caches previews: after a change, refresh the page in its [Post Inspector](https://www.linkedin.com/post-inspector/).

Deploying from a machine (what was done for the first deploy):

```bash
dotnet publish api -c Release -o .deploy/api
(cd web && npm ci && SITE_URL=https://ambitious-cliff-0b114c403.4.azurestaticapps.net npm run build) && node scripts/prepare-swa-dev.mjs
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
