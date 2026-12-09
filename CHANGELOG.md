# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- Admin and API (backlog group D): quote requests are stored (type `devis`, status `nouvelle → traitee`, 90-day TTL, message erased the day after the requested date) and listed in `/admin` under "Demandes de devis" with "Marquer comme traitée"; new route `GET /api/gestion/devis`, status change through `POST /api/gestion/demandes/{id}/statut`; the merchant email links to `/admin`; the demo reset adds a sample request (D2).
- Home page and content (backlog group C): open-now badge computed in the browser in Europe/Paris ("Ouvert · ferme à 14:00", "Fermé · ouvre à 19:00", "Fermé aujourd'hui"), with the weekly hours as the no-JS fallback (F14); new `annonces` collection shown as a banner on the home page between its dates, filtered in the browser too, with a "Menu de Noël" example (F3); next event teaser on the home page (F3); optional `image` (with `alt_fr`/`alt_en`) on events, shown in the agenda and the teaser (F13); review source on each review ("Avis fictif", "Avis Google") and optional `avis_google_url` in `site.json` (F4); globe + `FR | EN` language switch with `aria-current` (F8). Content images now go through Astro's image pipeline (AVIF/WebP, dimensions set, lazy) from `web/src/assets/images` (ADR 0005). On the demo site, the theme switcher also swaps the tagline, story, team, menu and baskets (`web/src/demo/<theme>.json`, hidden by CSS before paint; the API knows the demo baskets when `DEMO_MODE=true`; ADR 0006) (D1).
- Baskets (backlog group B): basket icon with the item count in the header when the `paniers` module is on, following the basket stored in the tab, and an empty basket with a link to the catalogue (F10); separate "Jour de retrait" and "Heure de retrait" blocks (F11); product options as chips with the extra price, sold-out options struck through and disabled (F12). Content: `paniers` gets `options_titre_fr`/`options_titre_en` (name of the choice) and `epuise` per option; `POST /api/commandes/paniers` refuses a sold-out option (400). Demo baskets get the v2 mockup's options.
- Booking forms (backlog group A): required fields marked `*` with a "Champs obligatoires *" line, inline errors under each field (`aria-invalid`, `aria-describedby`) with focus on the first one, submit button always enabled (F6/F9); allergy, diet or pregnancy callout with the phone number on `/reserver` (F7); groups callout linking to the quote form, highlighted at 12 people (F5); number of guests on room pages, sent as `personnes` to `POST /api/reservations/chambres` (1 to the room's `capacite`, else 400), stored as `quantite` and shown in `/admin` and the emails (D8). Theme token `error`.
- `docs/backlog.md`: work list from the decisions and feedback of 9 Dec 2026 (spec section 14), in two runs.
- Mockup v2 in `design/v2/`: desktop pages, new admin (overview and tabs by type, mobile and desktop), mobile screens with the run-1 changes.
- Lot 1 skeleton: solution `longere-du-lavoir.slnx`, Functions API (`api/`, .NET 10 isolated) with `GET /api/health` and a `TENANT_ID` check at startup, xUnit v3 tests (`api.Tests/`), Astro + Tailwind v4 site (`web/`) with theme tokens in `site.config.ts` and `fr`/`en` routing, SWA CLI config (`npm run dev`), `staticwebapp.config.json`.
- Dependabot entries for NuGet and npm; CI checks `dotnet format`.
- Lot 2 showcase site (P1, P2, P7, P9, P10): home, menu, rooms, baskets, events and contact pages in French and English (`/en/…` with English slugs), demo banner and theme switcher, self-hosted fonts, content collections (JSON, see ADR 0001), today's opening hours computed in Europe/Paris.
- Lot 3 Pages CMS (A1, A5): `.pages.yml` for every content collection, French labels for the merchant, media in `web/public/images`; `npm run build` checks that `.pages.yml` and the content files have the same fields, and content schemas are strict. Merchant guide in `docs/guide-commercant.md`.
- Lot 4 table booking and admin (P3, A2, A6, T1–T3): `GET /api/disponibilites/tables`, `POST /api/reservations/tables` (capacity per slot with ETag-guarded counters, 409 when full), booking island on `/reserver` (Preact), merchant page `/admin` with accept/refuse and a demo reset, `GET /api/gestion/demandes`, `POST /api/gestion/demandes/{id}/statut`, `POST /api/gestion/demo/reset`. Customer emails in French or English, merchant emails in French. Data stored in Cosmos DB (partition key `tenantId`, 90-day TTL) or in memory when `COSMOS_CONNECTION_STRING` is empty. Settings `DEMO_MODE`, `COSMOS_CONNECTION_STRING`, `COSMOS_DATABASE`, `COSMOS_GATEWAY_MODE`.
- Lot 5 takeaway baskets and event seats (P5, P6): cart page `/paniers/panier` (`/en/baskets/basket`) with pickup day and slot, order deadline and Stripe Checkout; seat booking on `/agenda` (free events become requests the merchant accepts, paid ones go to Checkout); thank-you page `/merci` (`/en/thank-you`). Routes `GET /api/disponibilites/paniers`, `POST /api/commandes/paniers`, `GET /api/disponibilites/evenements`, `POST /api/reservations/evenements`, `POST /api/stripe/webhook` (signed, idempotent; `checkout.session.expired` frees the places), `GET /api/suivi/{id}` (status only). Settings `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`. Pickup slots in `horaires.json` → `retrait` (ADR 0003). The demo reset adds a paid basket.
- Lot 6 rooms (P4, A4, T4): month calendar on each room page (nights `[arrival, departure[`, taken nights struck through, up to 14 nights), recap with 30 % deposit and balance, Stripe Checkout for the deposit, confirmation mail with the cancellation rule. Merchant blocks and iCal links in `/admin`. Routes `GET /api/disponibilites/chambres/{id}?mois=`, `POST /api/reservations/chambres`, `GET /api/chambres/{id}/calendar.ics?token=` (RFC 5545, no customer data), `GET /api/gestion/chambres`, `POST /api/gestion/chambres/{id}/blocages`; unblocking uses `POST /api/gestion/demandes/{id}/statut` with `annulee`. Setting `ICAL_SECRET`.
- Lot 7 SEO, legal and security (P8, T1, T2): legal notice, privacy policy and terms of sale (`/mentions-legales`, `/confidentialite`, `/cgv`; `/en/legal-notice`, `/en/privacy`, `/en/terms`) from a new `legal` content collection, linked from the footer and next to every payment button. schema.org JSON-LD built from content (Restaurant on the home page, LodgingBusiness on room pages, Event on the agenda, Product on baskets), Open Graph tags, `sitemap-index.xml` (`@astrojs/sitemap`, noindex pages left out) and `robots.txt`. Security headers in `staticwebapp.config.json` (CSP, HSTS, `nosniff`, `X-Frame-Options`, Referrer-Policy, Permissions-Policy) and a per-page hashed CSP `<meta>` for scripts and styles (`security.csp`).
- Rate limit of 30 form submissions per IP per day on every public POST route.
- Dev environment on Azure: Static Web App `swa-longere-dev` (Free), database `longere-dev` in a free-tier Cosmos account capped at 1,000 RU/s, €1 budget alert, deploy workflow `deploy-dev.yml` (push to `develop` or manual run with a ref), noindex dev copy. See `docs/deployment.md` and ADR 0004.
- `POST /api/devis`: group quote request emailed to the merchant through Brevo (`BREVO_API_KEY`, `MAIL_FROM`, `MAIL_FROM_NAME`, `MERCHANT_EMAIL`, `SITE_URL`); without a key, emails are skipped and only the subject is logged.

- `CLAUDE.md` with project guidance for Claude Code.
- `spec.md` (requirements and design), validated mockup in `design/`, project skills in `.claude/skills/`.
- Repository setup: `.gitattributes`, `.editorconfig`, README, changelog, PR template, CI workflow, Dependabot.
- Unattended cloud run setup: working rules and pre-approved dependencies in `CLAUDE.md`, deny rules in `.claude/settings.json`, `scripts/cloud-setup.sh`.

### Changed

- Dependabot groups only minor and patch updates (each major gets its own PR) and ignores TypeScript major updates in `/web` until `@astrojs/check` supports TypeScript 7.
- `.claude/settings.json`: `az` and `swa deploy` move from deny to ask, so Azure commands can run locally with approval (cloud sessions have no Azure credentials).
- URLs never end in `/`: `trailingSlash` is `never` in Astro and in `staticwebapp.config.json`, so canonical URLs answer 200 instead of a redirect.
- The basket page reserves space for the basket and pickup slots before they load (no layout shift).

- ADR 0002 accepted: the Cosmos SDK gets Newtonsoft.Json through Stripe.net; the Cosmos store works and its integration tests run against the emulator.

- CI runs on every pull request, so stacked PRs get checked.
- `CLAUDE.md`: how to run the Cosmos emulator in a cloud session; gotchas on Docker Hub rate limits and the setup script.
- `spec.md`: decisions of 8 Dec 2026 recorded (section 13), security policy (section 9) validated.
