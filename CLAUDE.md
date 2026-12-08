# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A **fictional demo site** ("La Longère du Lavoir": restaurant + 3 guest rooms + takeaway baskets in an invented Breton village) that Valérian shows to local businesses in Morbihan. The same code must become a real client's site **by configuration only**, at **€0 hosting per client**. Domain language (content, UI, skills, spec) is French; code, commits and docs are English.

Source documents, in order of authority:
- `intent.md`: why, users, features, constraints, out of scope.
- `spec.md`: requirements (P1–P10, A1–A6, T1–T4), data model, API table, delivery lots, open decisions (C1–C12). Still has open questions in section 13; per the `writing-spec` skill, the spec must be validated by Valérian before code is written.
- `design/`: validated mockup. `design/README.md` **supersedes spec sections 7–8** (screens, UX rules, theme tokens). `*.dc.html` files are a visual reference to translate into Astro + Tailwind, never to copy.
  - Exception: the "Allergie ou régime" chip in `design/Reserver.dc.html` is **removed** (spec C11, GDPR art. 9). Show "Allergie ou régime : appelez-nous" with a `tel:` link instead.
  - Mockup uses Google Fonts; production must self-host fonts (C12).

## Current state

No code yet: only `intent.md`, `spec.md`, `design/` and the project skills in `.claude/skills/`. The next step is lot 1 (Astro + Functions skeleton running locally with `swa start`).

CI (`.github/workflows/ci.yml`, job `build`) skips the API and site steps until `api/**/*.csproj` and `web/package-lock.json` exist. Dependabot covers GitHub Actions only for now: add the `nuget` and `npm` entries in lot 1.

## Stack and planned layout

Astro (static, TypeScript strict, Tailwind) + Azure Functions C# (.NET 10 isolated, **managed API** of an Azure Static Web App, Free plan) + Cosmos DB free tier + Stripe Checkout + Brevo mails + Pages CMS.

```
web/                       Astro site
  src/content/             collections edited by Pages CMS (Git is the CMS)
  src/content.config.ts    Zod schemas
  src/i18n/fr.json, en.json
  src/pages/               fr at root, en under /en/, plus /admin
  src/components/islands/  interactive islands (forms, calendar, basket), client:visible
  site.config.ts           tenant identity, enabled modules, theme tokens, demo flag
api/                       Functions: Functions/ (thin HTTP), Services/ (pure logic), Infrastructure/ (Cosmos, Stripe, Brevo)
api.Tests/                 xUnit
.pages.yml                 Pages CMS config
staticwebapp.config.json   apiRuntime "dotnet-isolated:10.0", admin role rules, security headers
swa-cli.config.json
```

## Commands (once lot 1 exists)

```bash
dotnet build api && dotnet test api.Tests
dotnet test api.Tests --filter "FullyQualifiedName~<TestName>"   # single test
cd web && npm run build          # must have zero TS errors and zero content warnings
swa start                        # site + API on http://localhost:4280 (Functions on :7071)
stripe listen --forward-to localhost:7071/api/stripe/webhook
stripe trigger checkout.session.completed
```

Before declaring anything done, follow the `verifying-changes` skill: build, test, `swa start`, real calls to each touched route, mobile (390 px) screenshot if UI changed, and a short report of what was and wasn't verified.

## Architecture rules that span files

- **Multi-tenant from day one.** Tenant comes from app setting `TENANT_ID`, never from the request. Every Cosmos document has `tenantId` as partition key; every query filters on it; a test enforces this. Anything business-specific (name, colors, modules) lives in config/content, never hard-coded.
- **Two data stores:** editorial content in Git (Markdown/YAML via Pages CMS, published by a rebuild in 1–3 min); transactional data in Cosmos containers `bookings` and `locks` (capacity counters with ETag conditional writes → 409 on conflict).
- **Managed API limits:** HTTP triggers only, no managed identity, no Key Vault. So GDPR purge = Cosmos TTL (90 days), no scheduled functions; secrets in SWA app settings / gitignored `local.settings.json`.
- **Content collections:** Zod schema, `.pages.yml` and i18n files must stay aligned (skill `adding-content-collection`). Bilingual fields come in pairs (`titre_fr`/`titre_en`). Never loosen a schema to make the build pass.
- **Server is the authority** for prices, deposits, capacity and status. Statuses: `demandee → confirmee | refusee`, `confirmee → annulee`; paid items `en_attente_paiement → confirmee` **only via the signed, idempotent Stripe webhook** (success page confirms nothing). Amounts in cents (`long`), computed in `decimal`. No Stripe script on our pages.
- **Rooms:** a stay occupies nights `[arrival, departure[`. Dates stored UTC, business logic in Europe/Paris (test DST changes).
- **Admin:** SWA built-in auth + `admin` role declared in `staticwebapp.config.json`; functions re-check `x-ms-client-principal`. `/admin` is noindex.
- **Demo-only UI** (banner "Site de démonstration · établissement fictif", theme switcher crêperie/gastro/ferme) shows only when `demo = true`.
- **Quality bars:** Lighthouse mobile ≥ 90 (Performance, Accessibility, SEO); touch targets ≥ 44 px; unavailable = struck through **and** disabled with `aria-label`; `aria-pressed` on chips; no trackers/cookies.
- Personal data (name, phone, email, language, special requests) is never logged. Table-booking `note` (≤ 500 chars) is nulled the day after the booking.

## Project skills

Use the matching skill in `.claude/skills/` rather than improvising: `creating-api-endpoint` (any `/api/*` route; tests before the function), `implementing-booking`, `integrating-stripe-checkout`, `adding-content-collection`, `checking-local-seo`, `verifying-changes`, `writing-spec`, `onboarding-new-client` (always ask Valérian before creating Azure resources or repos; check free quotas: 10 SWAs per subscription, one shared free Cosmos account).

## Gotchas

- .NET 8/9 support on SWA managed APIs ended 10 Nov 2026: use `dotnet-isolated:10.0`.
- SWA Free only offers GitHub and Microsoft Entra ID login (custom providers need Standard): the merchant needs one of those accounts (spec C3).
