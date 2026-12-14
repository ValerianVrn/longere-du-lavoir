# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A **fictional demo site** ("La Longère du Lavoir": restaurant + 3 guest rooms + takeaway baskets in an invented Breton village) that Valérian shows to local businesses in Morbihan. The same code must become a real client's site **by configuration only**, at **€0 hosting per client**. Domain language (content, UI, skills, spec) is French; code, commits and docs are English.

Source documents, in order of authority:
- `intent.md`: why, users, features, constraints, out of scope.
- `spec.md`: requirements (P1–P10, A1–A6, T1–T4), data model, API table, delivery lots, risks and decisions (C1–C12, section 13). Validated by Valérian on 8 Dec 2026 for lots 1–7; section 13 records the decisions (90-day TTL, table bookings always accepted by hand, room deposit refunded if cancelled 7+ days before arrival).
- `design/v2/`: validated mockup v2 (9 Dec 2026): desktop pages, new admin, and the run-1 changes on mobile. Its `README.md` lists the screens and the decisions taken with it.
- `design/`: validated mockup. `design/README.md` **supersedes spec sections 7–8** (screens, UX rules, theme tokens). `*.dc.html` files are a visual reference to translate into Astro + Tailwind, never to copy.
  - Exception: the "Allergie ou régime" chip in `design/Reserver.dc.html` is **removed** (spec C11, GDPR art. 9). Show "Allergie ou régime : appelez-nous" with a `tel:` link instead.
  - Mockup uses Google Fonts; production must self-host fonts (C12).

## Current state

Lot 1 (skeleton) is done: `api/` with `GET /api/health`, `api.Tests/`, `web/` (Astro + Tailwind v4, themes, fr/en), `npm run dev` runs `swa start`. Lot 2 (showcase site, `POST /api/devis`) is done. Content is JSON (ADR 0001). Lot 3 (Pages CMS) was replaced in run 4 by the content editor in `/admin` (ADR 0007). Lot 4 (table booking, `/admin`, admin APIs under `/api/gestion/*`) is done. Lot 5 (baskets and event seats, Stripe Checkout, webhook) is done; pickup slots live in `horaires.json` (ADR 0003). Lot 6 (rooms, blocks, iCal) is done. Lot 7 (legal pages, JSON-LD, sitemap, security headers) is done. Lot 8 (going live on Azure) is Valérian's call; don't start it. Backlog run 1 (groups A–F) is merged. Run 2 is merged: group G (desktop layout, `14:00` times) and group H (new admin: `Admin.tsx`, `GET /api/gestion/demandes?periode=`). Run 3 (group I) is merged. Run 4 (content editing in `/admin`, ADR 0007) is in stacked PRs: J1 schemas with French labels (`feature/backlog-j1-schemas`), J2 content API (`feature/backlog-j2-api`), J3 Contenu tab (`feature/backlog-j3-admin`).

A **dev environment** runs on Azure (`docs/deployment.md`, ADR 0004): Static Web App `swa-longere-dev` (Free) and database `longere-dev` in the shared free-tier Cosmos account. `.github/workflows/deploy-dev.yml` deploys every push to `develop`, or any ref from the manual run. Creating, changing or deleting Azure resources and deploying still need Valérian; `az` and `swa deploy` are in the `ask` list of `.claude/settings.json`.

CI (`.github/workflows/ci.yml`, job `build`) runs on every pull request.

**Next work:** once run 4 is merged, create the GitHub App and set its four settings on the dev SWA (`docs/deployment.md`, Valérian). Then lot 8 (going live) when Valérian decides.

### Lot 1 decisions

- One solution at the root (`longere-du-lavoir.slnx`), `Directory.Build.props` (net10.0, `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`), central package management in `Directory.Packages.props`.
- `api/Api.csproj` (isolated worker, ASP.NET Core integration) and `api.Tests/Api.Tests.csproj`. `ITenantContext` reads `TENANT_ID` and fails at startup if it's missing. First route: `GET /api/health` → `{"status":"ok","tenant":"demo"}`.
- `api/local.settings.example.json` is committed (`TENANT_ID=demo`); the real `local.settings.json` is gitignored.
- `web/site.config.ts` holds tenant identity, `demo: true` and the three themes' tokens from `design/README.md`, exposed as CSS variables in Tailwind v4 `@theme`. Astro i18n: `fr` at the root, `en` under `/en/`.
- Root `package.json` with the SWA CLI as a dev dependency: `npm run dev` runs `swa start` (`swa-cli.config.json`: app `web`, output `dist`, api `api`, dev server `http://localhost:4321`).
- Node `engines: >=22.23.4` (Astro 7's minimum; cloud sessions have Node 22.23, CI 24, Valérian's machine 26).

## Stack and planned layout

Astro (static, TypeScript strict, Tailwind) + Azure Functions C# (.NET 10 isolated, **managed API** of an Azure Static Web App, Free plan) + Cosmos DB free tier + Stripe Checkout + Brevo mails. Content is edited in `/admin` and committed to Git by the API through a GitHub App (ADR 0007).

```
web/                       Astro site
  src/content/             JSON collections edited in /admin (Git is the store)
  src/lib/schemas.ts       Zod schemas with French labels: the only description of the content
  src/content.config.ts    Astro collections built from them
  src/i18n/fr.json, en.json
  src/pages/               fr at root, en under /en/, plus /admin
  src/components/islands/  interactive islands (forms, calendar, basket), client:visible
  site.config.ts           tenant identity, enabled modules, theme tokens, demo flag
api/                       Functions: Functions/ (thin HTTP), Services/ (pure logic), Infrastructure/ (Cosmos, Stripe, Brevo)
api.Tests/                 xUnit
api/content-schemas.json   JSON Schemas written by the web build (web/scripts/content-schemas.ts), committed
staticwebapp.config.json   apiRuntime "dotnet-isolated:10.0", admin role rules, security headers
swa-cli.config.json
```

## Commands (once lot 1 exists)

```bash
dotnet build api && dotnet test api.Tests
dotnet test api.Tests --filter-method "*<TestName>*"   # single test (Microsoft.Testing.Platform)
cd web && npm run build          # must have zero TS errors and zero content warnings
swa start                        # site + API on http://localhost:4280 (Functions on :7071)
stripe listen --forward-to localhost:7071/api/stripe/webhook
stripe trigger checkout.session.completed
```

Before declaring anything done, follow the `verifying-changes` skill: build, test, `swa start`, real calls to each touched route, mobile (390 px) screenshot if UI changed, and a short report of what was and wasn't verified.

## Architecture rules that span files

- **Multi-tenant from day one.** Tenant comes from app setting `TENANT_ID`, never from the request. Every Cosmos document has `tenantId` as partition key; every query filters on it; a test enforces this. Anything business-specific (name, colors, modules) lives in config/content, never hard-coded.
- **Two data stores:** editorial content in Git (JSON, edited in `/admin` and committed by the API, published by a rebuild in about 2 min); transactional data in Cosmos containers `bookings` and `locks` (capacity counters with ETag conditional writes → 409 on conflict).
- **Managed API limits:** HTTP triggers only, no managed identity, no Key Vault. So GDPR purge = Cosmos TTL (90 days), no scheduled functions; secrets in SWA app settings / gitignored `local.settings.json`.
- **Content collections:** the Zod schema in `web/src/lib/schemas.ts` (with a French `.meta({ title })` on every field) and the i18n files must stay aligned (skill `adding-content-collection`). Bilingual fields come in pairs (`titre_fr`/`titre_en`). Never loosen a schema to make the build pass.
- **Server is the authority** for prices, deposits, capacity and status. Statuses: `demandee → confirmee | refusee`, `confirmee → annulee`; paid items `en_attente_paiement → confirmee` **only via the signed, idempotent Stripe webhook** (success page confirms nothing). Amounts in cents (`long`), computed in `decimal`. No Stripe script on our pages.
- **Rooms:** a stay occupies nights `[arrival, departure[`. Dates stored UTC, business logic in Europe/Paris (test DST changes).
- **Admin:** SWA built-in auth + `admin` role declared in `staticwebapp.config.json`; functions re-check `x-ms-client-principal`. `/admin` is noindex.
- **Demo-only UI** (banner "Site de démonstration · établissement fictif", theme switcher crêperie/gastro/ferme) shows only when `demo = true`.
- **Quality bars:** Lighthouse mobile ≥ 90 (Performance, Accessibility, SEO); touch targets ≥ 44 px; unavailable = struck through **and** disabled with `aria-label`; `aria-pressed` on chips; no trackers/cookies.
- Personal data (name, phone, email, language, special requests) is never logged. Table-booking `note` (≤ 500 chars) is nulled the day after the booking.

## Working rules

These come from Valérian's personal instructions, which cloud sessions don't load.

- **Git flow:** `main` = production, `develop` = integration (default). Both are protected (PR + green `build` check, enforced for admins). Start each task from an up-to-date develop: `git fetch origin && git switch -c feature/<topic> origin/develop` (`fix/<topic>` for bugs, kebab-case). Never reuse a merged branch, never commit to `main` or `develop`, never force push or rewrite shared history.
- **Commits:** conventional and lower case (`feat:`, `fix:`, `refactor:`, `test:`, `doc:`, `build:`, `ci:`, `perf:`, `chore:`). One topic per commit; each commit builds and passes tests.
- **PRs** go into `develop`. Every description ends with the checklist: tests pass · docs updated (or "no doc impact") · no secrets. Never merge a PR: Valérian merges, with merge commits only.
- **Docs in the same PR:** README / `docs/` / this file when behavior, setup, commands, config or env vars change; a `CHANGELOG.md` entry under "Unreleased"; non-obvious lessons under "Gotchas" below; significant design decisions as short ADRs in `docs/adr/NNNN-title.md` (context, decision, consequences).
- **Tests:** never delete, skip or loosen a test to make it pass. If tests already failed before your change, stop and report it.
- **.NET checks before committing:** `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`. Site: `npm run build` in `web/`. 4 spaces for C#, 2 for XML/csproj/json/yaml (`.editorconfig`).
- **Secrets:** never committed. Gitignored `local.settings.json` / `.env`, with an example file without values.
- **Never without Valérian:** merging PRs, deleting branches/tags/releases, `git reset --hard`, `git clean`, `rm -rf`, creating repos, creating or deleting cloud resources, deploying, changing repo or cloud settings, publishing packages.
- **Dependencies:** only those listed below are pre-approved. Ask before adding any other.
- Stop every server or browser process you started before finishing.

### Pre-approved dependencies (lots 1–7)

- .NET: `Microsoft.Azure.Functions.Worker`, `Microsoft.Azure.Functions.Worker.Sdk`, `Microsoft.Azure.Functions.Worker.Extensions.Http.AspNetCore`, `Microsoft.Azure.Cosmos`, `Stripe.net`, `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `NSubstitute`, `Microsoft.Extensions.TimeProvider.Testing`. Brevo is called with `HttpClient` (no SDK). The iCal feed is written by hand (RFC 5545).
- Web: `astro`, `@astrojs/check`, `typescript`, `tailwindcss`, `@tailwindcss/vite`, `@astrojs/sitemap`, `@astrojs/preact` + `preact` (islands), `@fontsource/inter`, `@fontsource/bricolage-grotesque`, `@fontsource/cormorant-garamond`, `@fontsource/young-serif`.
- Root: `@azure/static-web-apps-cli` (dev dependency). Lighthouse runs through `npx`, not as a dependency.

## Unattended (cloud) runs

When no one is there to answer (a cloud session started for the night), these rules replace "ask Valérian":

- **One stacked PR per lot** (or per backlog group). The first branches from `origin/develop`; each next one branches from the previous branch, and its PR targets that branch. Name branches `feature/lot-<n>-<topic>` or `feature/backlog-<group>-<topic>`.
- **Merging a stack** (Valérian): merge the first PR into `develop`, then change the next PR's base to `develop` *before* merging it, and so on. Merging a PR into its old base after that base was merged leaves its work outside `develop` (this happened with #10–#16 on 9 Dec 2026, fixed by #18).
- **Opening PRs:** `gh pr create` fails through the cloud proxy (GraphQL). Use REST: `gh api repos/ValerianVrn/longere-du-lavoir/pulls -f title="feat: …" -f head=feature/lot-2-vitrine -f base=feature/lot-1-socle -F body=@/tmp/pr-body.md`. Wait for the CI `build` check (`gh api repos/ValerianVrn/longere-du-lavoir/commits/<sha>/check-runs`) and fix failures before moving on.
- **The PR body is the morning report:** what was built (requirement ids), the `verifying-changes` report (commands, OK/failed), what couldn't be verified and why, and a "Blocked / to decide" section.
- **When blocked** (a missing decision, a dependency not on the list, tests failing before your change, a spec contradiction): don't guess on product or legal questions. Write it under "Blocked / to decide", finish what doesn't depend on it, and stop the run if later lots depend on it. Purely technical choices: pick the simplest option that fits the spec and note it in the PR.
- **No real keys** for Stripe, Brevo or Cosmos. Put each service behind an interface with a fake. Cosmos: integration tests use the Linux emulator (see below); unit tests use an in-memory fake. Stripe webhook: test with signatures computed in the test from a test secret. List end-to-end checks that need real keys as unverified.
- **Verification:** run the `verifying-changes` loop for each lot, with 390 px screenshots from Chrome (`$CHROME_PATH`) when UI changed, attached to the PR or described. Lighthouse mobile (skill `checking-local-seo`) for lots 2 and 7.
- **Cosmos emulator in a cloud session** (checked 8 Dec 2026: answers HTTP 200 about 5 s after starting):
  1. Nothing starts Docker: run `dockerd > /tmp/dockerd.log 2>&1 &` first, as root, and wait a few seconds.
  2. `docker run -d --name cosmos -p 8081:8081 mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-preview` (1.6 GB; pulled again on each new machine). Poll `http://localhost:8081/` until it answers.
  3. It serves plain HTTP and only gateway mode: configure the SDK with `ConnectionMode.Gateway` and the emulator's well-known key, in test configuration only.
  4. In lot 1 or the first lot that touches Cosmos, check that ETag conditional writes (412 → 409) and TTL work against it. Whatever it doesn't support is tested against the fake and listed as unverified in the PR.
  5. Remove the container and stop `dockerd` before finishing.
- The setup script for the cloud environment is `scripts/cloud-setup.sh` (.NET 10 SDK, Azure Functions Core Tools). If `dotnet` or `func` is missing, report it in the PR rather than working around it.

## Project skills

Use the matching skill in `.claude/skills/` rather than improvising: `creating-api-endpoint` (any `/api/*` route; tests before the function), `implementing-booking`, `integrating-stripe-checkout`, `adding-content-collection`, `checking-local-seo`, `verifying-changes`, `writing-spec`, `onboarding-new-client` (always ask Valérian before creating Azure resources or repos; check free quotas: 10 SWAs per subscription, one shared free Cosmos account).

## Gotchas

- `web/scripts/content-schemas.ts` (run by `npm run build`) fails when a field has no French label, and rewrites `api/content-schemas.json`: commit it (CI checks it matches). It runs with Node's type stripping, so `web/src/lib/schemas.ts` must keep no relative import. Zod schemas are strict objects, so a field added to a content file must also be added to the schema. `refine` rules don't reach the JSON Schema: the API can't check them, only the build.

- Content files are JSON, not YAML (ADR 0001): the API reads them with System.Text.Json and no YAML parser is approved.
- English pages use English slugs (`/en/menu`, `/en/book`, `/en/rooms`…): always build links with `path()` / `chambrePaths()` from `web/src/i18n/routes.ts`.

- xUnit v3 4.x only runs on Microsoft.Testing.Platform with the .NET 10 SDK: `global.json` opts `dotnet test` in. Filters are `--filter-method` / `--filter-class`, not `--filter`.
- `swa start` needs nothing else running on 4280, 4321 or 7071; a leftover `func` process makes the API answer 502.
- `staticwebapp.config.json` sits at the repo root; `swa-cli.config.json` points the CLI at it (`swaConfigLocation`). The deploy workflow (lot 8) must make it reachable from the app location.

- Azure CLI 2.88: `az cosmosdb create` has no `--total-throughput-limit` or `--no-wait`. The account cap is set afterwards with `az rest --method patch` on the account (`api-version=2024-11-15`, body `{"properties":{"capacity":{"totalThroughputLimit":1000}}}`).
- Deploys upload prebuilt output: `staticwebapp.config.json` must be inside `web/dist` (`npm run build` writes it there with the CSP hashes; `scripts/prepare-swa-dev.mjs` adds the dev noindex), or SWA ignores the API runtime, routes and headers.
- The subscription holds other projects: the cost budget filters on `rg-longere-dev` and `rg-longere-shared`, otherwise it would fire on their costs.
- TypeScript stays on 6: `@astrojs/check` (used by `npm run build`) only accepts TypeScript 5–6 as a peer, and TypeScript 7 makes `npm ci` fail with ERESOLVE. Dependabot ignores TypeScript major updates in `/web` until a version of `@astrojs/check` supports 7; then remove the ignore rule in `.github/dependabot.yml`.
- .NET 8/9 support on SWA managed APIs ended 10 Nov 2026: use `dotnet-isolated:10.0`.
- Cloud sessions: Docker Hub refuses image pulls with 429 (rate limit). Pull from Microsoft's registry (`mcr.microsoft.com`) only, and don't base tests on Docker Hub images.
- Cloud environment setup script runs before the repo is cloned: paste the contents of `scripts/cloud-setup.sh` into the environment settings; calling the file fails with "No such file or directory".
- The Functions host reserves the `admin` route prefix ("conflicts with built in routes", the function silently 404s): admin APIs live under `/api/gestion/*`.
- `Microsoft.Azure.Cosmos` loads `Newtonsoft.Json` at runtime even with a System.Text.Json serializer. It comes transitively with Stripe.net (ADR 0002): don't remove Stripe.net from the API without adding Newtonsoft.Json.
- The Cosmos emulator (vnext-preview) never deletes expired documents: TTL deletion is only tested against a real account (`COSMOS_TEST_TTL=true`).
- Without `STRIPE_SECRET_KEY`, checkout is offline: orders stay `en_attente_paiement`. To confirm one locally, post an event to `/api/stripe/webhook` signed with `STRIPE_WEBHOOK_SECRET` (HMAC-SHA256 of `timestamp.payload`, header `t=…,v1=…`), or use `stripe listen`.
- An Astro island must not ship personal data to the browser cache: the admin island fetches with `cache: 'no-store'`, and the SWA login redirect shows up as `res.redirected`, not as a 401.
- Room nights are counters `nuit:{room}:{date}` with capacity 1, shared by stays and merchant blocks (type `blocage`, no customer, never emailed or listed as a request). A stay or block writes all its nights in one transactional batch, so a partial overlap holds nothing.
- iCal tokens are HMACs of `ICAL_SECRET` (per tenant and room), not stored anywhere: rotating the secret invalidates every feed URL given to Booking or Airbnb.
- The SWA CLI ignores `trailingSlash` (it always redirects `/carte` → `/carte/`) and applies `globalHeaders` only when serving a built folder, not when proxying `astro dev`. Azure's documented behavior with `"trailingSlash": "never"` is 200 at `/carte` from `carte/index.html`.
- The CSP header has no `'unsafe-inline'`: `web/scripts/csp-header.mjs` (end of `npm run build`) hashes every inline `<script>` and `<style>` of every built page into the `web/dist/staticwebapp.config.json` copy. The repo-root file only holds the other directives, so serve the built site with `npx swa start web/dist --api-location api --swa-config-location web/dist` to test it. Astro's per-page `<meta>` CSP (`security.csp`) skips `is:inline` elements and only covers what follows it, so it can't be relied on alone. Inline `style="…"` attributes fail the build: use classes.
- A legal page id added to `web/src/content/legal` gets no route (the editor can't add one: the collection is `fixe`): the three pages are fixed in `web/src/pages` and `web/src/i18n/routes.ts`.
- Content images live in `web/src/assets/images` while content stores `/images/<file>` (ADR 0005): `Photo.astro` resolves the path and renders `<Picture>` (AVIF/WebP). A path with no file fails the build; don't put images in `web/public/images`.
- SWA Free only offers GitHub and Microsoft Entra ID login (custom providers need Standard): the merchant needs one of those accounts (spec C3).
- Demo theme content (ADR 0006) lives in `web/src/demo/<theme>.json`, outside the collections and the editor, validated by the schemas in `web/src/lib/schemas.ts`. The API reads their baskets only when `DEMO_MODE=true`.
- Desktop (run 2) starts at `lg` (1024 px): add `lg:` classes only, so the 390 px rendering stays identical; check it with a pixel diff against `origin/develop`. Use the `wrap` utility (1200 px, centred) plus an explicit `lg:px-10`. `<Photo>` puts its class on the `<img>`, not the `<picture>`, and its default `w-full` / `rounded-theme` are dropped when the class has a `w-` / `rounded-` utility (same weight, so the default would win): place a photo in a grid from its parent (`lg:[&>:first-child]:col-start-2`). A desktop-only submit button outside its form uses `form="<id>"`.
- A page's inline `<script is:inline>` must go in `<Fragment slot="head">` / `slot="head"` of `Base.astro`: Astro's CSP `<meta>` blocks inline scripts that come after it, and the body comes after it.
- The SWA CLI's trailing-slash redirect drops the query string (`/paniers/panier?ajout=x` → `/paniers/panier/`): test with the slash. It also reads `staticwebapp.config.json` once at startup (restart it after a rebuild to get new CSP hashes), and a killed `swa start` can leave its `msha/server.js` running on 4280 (`pgrep -af static-web-apps`).
- Table capacity is per service, not per arrival slot: one counter `table:{date}:{midi|soir}` (`TableSlots.CounterKey(date, service)`) for every slot of the service.
- Festive menus (`menus-fetes/*.json`) use their file name as the anchor on the menu page, one section per id holding every demo theme's block: link to `/carte#<id>`, never to a theme-prefixed anchor.
- Content API (ADR 0007): the GitHub client sits behind `IContentRepository` (fake in `api.Tests/Fakes`, plus `FakeGitHub`, an in-memory GitHub REST handler for the real client). Uploaded images are Git blobs with no commit; the next `PUT` lists them in `images` and commits them with the content, so the build never sees a photo path with no file. The validator reads Zod's JSON Schema output (`io: 'input'`): a field with a `.default()` is optional there.
- Saved content keeps the repository's format (2-space indent, UTF-8 as is, final newline, fields in schema order): a save with no change gives the same blob sha and makes no commit.
- The public address differs per environment: build with `SITE_URL` (the dev workflow passes `DEV_URL`) and read `import.meta.env.SITE`, never `siteConfig.url`, which is only the fallback. A wrong address breaks link previews (`og:url`, `og:image`).
- The merchant web app manifest is `/espace-commercant.webmanifest`, outside `/admin`: browsers fetch manifests without cookies, and `/admin*` requires the admin role (it would redirect to the login page).
- Content editor (`AdminContent.tsx`, `ContentForm.tsx`, `web/src/lib/contentEditor.ts`): `validate` mirrors the API's `JsonSchemaValidator` and `extraChecks` the schemas' `refine` rules; change one, change the other. The CSP allows `img-src 'self' data:` only, so photo previews are `data:` URLs (no `blob:`), and existing photos show through `/admin/images.json` (built thumbnails), since `/images/<file>` is not a public URL.
