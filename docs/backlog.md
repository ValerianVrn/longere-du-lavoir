# Backlog

Decisions of 9 Dec 2026 (spec section 14) and Valérian's feedback on the dev site. Work through **run 1** group by group, one stacked PR per group, following `CLAUDE.md` "Unattended (cloud) runs". Tick an item (`[x]`) in the same PR that delivers it. Every item ends with the `verifying-changes` loop; UI items need 390 px screenshots in the PR.

Ids: `D` = product decision, `F` = feedback.

Design: `design/` (v1, mobile) and `design/v2/` (desktop, new admin, and mobile screens showing the run-1 changes: `AccueilMobile`, `ReserverMobile`, `ChambreMobile`, `PanierMobile`). Follow v2 wherever it covers an item.

## Run 1 (ready)

### Group A — Booking forms (`feature/backlog-a-forms`)

- [x] **F6/F9 Required fields visible.** On the table, room, basket and event forms, required fields (name, phone, email, and any other field the server requires) show `*` in their label, the form starts with "Champs obligatoires *" (en: "Required fields *"), and submitting with an empty or invalid field shows a message under that field (`aria-describedby`, `aria-invalid`) and moves focus to the first one. The submit button stays enabled. Files: `web/src/components/islands/{TableBooking,RoomBooking,BasketOrder,EventBooking}.tsx`, `web/src/i18n/*.json`.
- [x] **F7 Allergy callout.** In `TableBooking.tsx`, the line under the note becomes a visible callout (soft background, icon, `accent` border) placed with the special requests: "Allergie, régime ou grossesse : appelez-nous" + `tel:` link (en: "Allergy, diet or pregnancy: call us"). Nothing is collected (spec C11). Contrast WCAG AA.
- [x] **F5 Groups callout.** On `/reserver` (and `/en/book`), a callout "Plus de 12 personnes ? Demandez un devis" links to the group quote form. It's always visible, and gets the accent style plus an `aria-live` announcement when the people stepper reaches its maximum (12).
- [x] **D8 Number of guests for rooms.** `RoomBooking.tsx` asks for the number of guests (stepper, 1 to the room's `capacite`). `POST /api/reservations/chambres` takes it, refuses 0 or more than `capacite` (400), stores it as `quantite`, and shows it in `/admin` and the emails. Tests first (skill `creating-api-endpoint`).

### Group B — Baskets (`feature/backlog-b-baskets`)

- [x] **F10 Basket in the header.** A basket icon with the item count (`aria-label` "Panier, 2 articles") is always in the header when the `paniers` module is on, and links to `/paniers/panier`. The count follows the basket stored in the browser. The basket page has an empty state with a link to the catalog.
- [x] **F11 Pickup day and time separated.** In `BasketOrder.tsx`, "Jour de retrait" and "Heure de retrait" are two titled blocks (`fieldset` + `legend`), visually separated.
- [x] **F12 Options as chips.** Product options (size, garnish…) are chips with `aria-pressed` (one choice per option group, with the extra price on the chip), not a dropdown. Same rules as the mockup's chips (48 px, unavailable = struck through and disabled).

### Group C — Home page and content (`feature/backlog-c-home`)

- [x] **F14 Open now.** On the home page, a clear badge: "Ouvert · ferme à 14:00" / "Fermé · ouvre à 19:00" / "Fermé aujourd'hui" (en too), computed **in the browser** (the page is static) from the opening hours and exceptional closures, in Europe/Paris. The build-time text stays as a no-JS fallback. Not only a colour: text + icon. File: `web/src/components/TodayHours.astro` + a small inline or island script.
- [x] **F3 Announcements and next event.** New collection `annonces` (text fr/en, optional link, start date, end date), with Zod schema, `.pages.yml` (French labels) and an example "Menu de Noël". The home page shows the current announcement as a banner, filtered by date in the browser too, so it disappears on the end date without a rebuild. The home page also shows the next event from `evenements` (title, date, link to the agenda). Skill `adding-content-collection`.
- [x] **F13 Event photo or flyer.** `evenements` gets an optional `image` with `alt_fr`/`alt_en` (required when there's an image). It's shown in the agenda and in the home teaser, with fixed dimensions, lazy loading and a modern format. `.pages.yml` updated.
- [x] **F4 Review source.** Each review shows its source ("Avis fictif" in the demo; "Avis Google" when `source: google`). `site.json` gets an optional link to the Google page, shown under the reviews. Add the real-client procedure to `docs/guide-commercant.md` and the `onboarding-new-client` skill: copy chosen reviews by hand, no Google API.
- [x] **F8 Language switch.** Globe icon + `FR | EN` in the header, current language highlighted (`aria-current`), other language with `lang` and `hreflang`. No flags.
- [x] **D1 Content per demo theme.** When `demo = true`, the theme switcher also swaps the content to match the mockup's `CONTENT`, `CARTES` and `BASKETS` objects (`design/*.dc.html`): tagline, story, team roles, menu, baskets. With `demo = false`, there's one content set and nothing extra ships. Pick the simplest approach that keeps Lighthouse mobile ≥ 90 and causes no layout shift, and write an ADR (`docs/adr/`).

### Group D — Admin and API (`feature/backlog-d-admin`)

- [x] **D2 Quote requests in /admin.** `POST /api/devis` also stores a `devis` document (Cosmos, `tenantId`, 90-day TTL; message nulled like the table `note` if it's free text, see spec section 9). `/admin` lists them in the existing style, with "Marquer comme traitée" (status `nouvelle → traitee`). The merchant email says a request is waiting, with the `/admin` link. Tests first.
- [x] **D7 Check-in and check-out times in the CMS.** Move the 16:00 and 11:00 constants out of `RoomNights` into content: per room in `chambres`, or in `site.json` if one value for all is simpler; say which in the PR. Zod + `.pages.yml` + API content reader stay aligned. Shown on room pages and in emails.
- [x] **F17 Admin shortcut.** A web app manifest for `/admin` (name "Espace commerçant", icons, `start_url: /admin`, `display: standalone`), linked only from the admin page. Add a section to `docs/guide-commercant.md`: "Ajouter l'espace commerçant à l'écran d'accueil" (iPhone and Android steps).

### Group E — Security and docs (`feature/backlog-e-csp-docs`)

- [x] **D9 Strict CSP header.** The `Content-Security-Policy` header no longer contains `'unsafe-inline'`. At build time, write the hashes of every inline script and style into the CSP of `staticwebapp.config.json` (the copy in `web/dist` for deployment; keep the repo file's other directives). Check with Chrome on the built site (`npx swa start web/dist …`) that no page has a CSP error in the console, the theme switcher and islands work, and the deployed dev site still loads. If a single header for all pages gets too long (SWA limits), report it in "Blocked / to decide" instead of loosening it.
- [x] **D10 Spec section 6.** Add the routes the lots added (`/api/gestion/*` instead of `/api/admin/*`, availability routes for baskets and events, `/api/suivi/{id}`, `/api/gestion/chambres`, and any route added by this run) to spec section 6.
- [x] **D11 Onboarding legal step.** Add to `.claude/skills/onboarding-new-client/SKILL.md`: fill in the legal pages' `[à compléter]` (SIRET, publication director) and `[médiateur à désigner]` (consumer mediator, mandatory for B2C sales), and have the texts reviewed before going live.

### Group F — Photos (`feature/backlog-f-photos`)

- [x] **F2 Free photos.** Replace every photo placeholder (home, house, team, dishes, rooms, baskets, events) with photos from Wikimedia Commons, searched through its public API (`commons.wikimedia.org/w/api.php`, no key, a descriptive User-Agent), saved in `web/src/assets/images` (ADR 0005). Rules:
  - licences allowed: public domain, CC0, CC BY, CC BY-SA;
  - no identifiable brand or shop front, and no recognisable faces for "team" photos (hands, backs or details instead);
  - a Breton or French countryside look;
  - resized for the web (max 1600 px wide, modern format through Astro's image pipeline), with dimensions set;
  - `alt_fr`/`alt_en` describing the photo;
  - author, licence, licence URL and file page for each in `web/src/content/credits.json`, taken from the API's `extmetadata` (never guessed), shown on the legal notice page.

## Run 2 (design validated 9 Dec 2026: `design/v2/`)

Starts after run 1 is merged (it builds on the same components). One stacked PR per group. Desktop screenshots (1440 px) and mobile (390 px) in every PR.

### Group G — Desktop layout (`feature/backlog-g-desktop`)

- [x] **F1 Desktop public pages** from `design/v2/`: header with full navigation, globe + FR | EN and basket (`Main`), home (`Main`, `AccueilGastro`, `AccueilFerme`), menu (`BureauCarte`), table booking (`BureauReserver`), room page (`BureauChambre`), basket (`BureauPanier`). Sticky recap and summary cards on desktop only. Breakpoints with Tailwind (mobile first): the 390 px rendering must not change except for the run-1 items. Content capped at 1200 px.
- [x] **F1b Pages not drawn** (room list, basket catalog, agenda, contact and quotes, empty basket, thank-you, legal pages, 404, English pages): the same desktop treatment, in the v2 style (header, max width, two columns where a list or form benefits).
- [x] **Time format**: every displayed time is written `14:00` (fr and en), not `12 h 30`, in pages, islands and emails.
- [x] Lighthouse mobile ≥ 90 still holds (skill `checking-local-seo`), and the desktop pages have no horizontal scroll from 1024 to 1920 px.

### Group H — New admin (`feature/backlog-h-admin`)

- [x] **F15/F16 API**: a range route, e.g. `GET /api/gestion/demandes?periode=jour|7j|30j&type=`, which returns the requests of every type (tables, room arrivals, baskets, event seats, quotes) sorted by date, plus counts per type and "à traiter", plus today's totals for the tiles (covers lunch / dinner, room arrivals, baskets to prepare). Targeted Cosmos queries (partition `tenantId`), tests first. Quote requests are returned whatever the period.
- [x] **F15/F16 Desktop admin** (`AdminBureau`): vertical tabs with counts (À traiter, Tout, Tables, Chambres, Paniers, Soirées, Devis), opens on **Tout**; period buttons Aujourd'hui / 7 jours / 30 jours; 4 summary tiles; one table (Quand, Type, Client + phone link, Détail, Suite à donner) with the inline accept/refuse confirmation; "N demandes à traiter" in `aria-live`.
- [x] **F15/F16 Mobile admin** (`AdminMobile`): 2-column grid of tab buttons with counts, cards grouped by day, opens on **À traiter**; targets 48–52 px.
- [x] **Quotes**: "Marquer comme traitée" acts at once, with a "Remettre à traiter" undo (status `traitee → nouvelle` allowed for quotes only).
- [x] Room blocks and iCal links (today in `/admin`, lot 6) keep working, in the Chambres tab.

## Run 3 (decisions of 9 Dec 2026, evening: spec section 15)

Valérian's feedback after trying runs 1 and 2 on dev. **One PR** from `origin/develop`, branch `feature/backlog-i-feedback`, following `CLAUDE.md` "Unattended (cloud) runs". Tests first for every API change. Screenshots at 390 px and 1440 px for UI items.

### Group I — Feedback on dev (`feature/backlog-i-feedback`)

- [x] **I1 Table capacity per service.** `capacite` in `horaires.json` is the number of covers for the whole service (lunch or dinner), no longer per 30-minute arrival slot (today a 24-seat room can take 4 × 24 covers over one lunch). One capacity counter per date and service (`TableSlots.CounterKey(date, service)` → `table:{date}:{service}`); every slot of a service shows the service's remaining covers; the 409 "complet" path is unchanged. Update `TableSlots`, `TableBookingService`, `DemoService` and the tests that use `CounterKey`. Existing counters on dev are short-lived test data: no migration. Update the field's description in `.pages.yml`, spec P3 and `docs/guide-commercant.md`.
- [x] **I2 Maximum covers per booking editable.** Move the 12 (`TableBookingService.MaxCovers`, `MAX_COVERS` in `TableBooking.tsx`) to a top-level `couverts_max` in `horaires.json` (Zod schema, C# `Horaires`, `.pages.yml`, test fixture `TestContent.Files`). The API validates with it; the island gets it as a prop; the group callout text uses it.
- [x] **I3 Admin bar.** `/admin` gets its own bar as in `design/v2/AdminBureau.dc.html`: "Espace commerçant", "Voir le site" (home link), "Se déconnecter" (`/.auth/logout?post_logout_redirect_uri=/`), instead of the public site header (no menu, basket or language switch). The admin stays **French only**. Mobile and desktop.
- [x] **I4 "Demain" period.** Period buttons Aujourd'hui / **Demain** / 7 jours / 30 jours (`AdminPeriod.Parse` accepts `demain`; `GET /api/gestion/demandes?periode=demain`). With Demain, the summary tiles show tomorrow's totals (covers lunch / dinner, room arrivals, baskets to prepare) and their labels say "demain". Tests first.
- [x] **I5 Type labels in distinct colours.** Today every type label in `Admin.tsx` is `bg-soft`. One fixed tint per type, the same in the three themes: Table blue, Chambre violet, Panier green, Soirée amber, Devis rose (light background, dark text, contrast ≥ 4.5:1, checked). Each label also has a small inline SVG icon, so the type never relies on colour alone. The tab buttons show the type's colour as a dot.
- [x] **I6 Demo data for every tab.** The demo reset (`DemoService`) also creates a **confirmed** room stay (arrival within 7 days), a confirmed event seat and a confirmed basket order, so the Chambres, Soirées and Paniers tabs aren't empty in a demo. They are created as if the Stripe webhook had confirmed them (no Stripe call), hold their capacity like real ones, and send no email.
- [x] **I7 Christmas menu.** The "Menu de Noël" banner (`annonces/menu-de-noel.json`) leads to an actual menu: a Christmas menu in content (CMS-editable, fr/en, dishes and price, dates), shown as a section with an anchor on `/carte` and `/en/menu` (also in the gastro and ferme demo themes), only while its dates are current. The banner links to that section; a "Réserver" link sits next to it. Skill `adding-content-collection` (schema, `.pages.yml`, i18n aligned).
- [x] **I8 Christmas event.** Replace "Soirée contes et cidre" (`evenements/soiree-contes.json`, a painting) with a Christmas event in December 2026 (e.g. "Veillée de Noël : chants et crêpes", Saturday 19 Dec 2026, 19:00), with a real photo from Wikimedia Commons (same rules as F2: allowed licences, no identifiable faces or brands, credits from the API's `extmetadata`). Remove `veillee-bougie.jpg` and its credit if nothing else uses it. Keep the fest-noz.
- [x] **I9 Basket leftovers from run 2.** Desktop basket lines show the product photo (120 px, as in `design/v2/BureauPanier.dc.html`); pass optimised image URLs to the island. The gastro home page's basket teaser shows a gastro basket, not the first crêperie one.
- [x] **I10 Docs.** `docs/deployment.md`: how the dev Stripe sandbox is set up (restricted key with **Checkout Sessions: Write** only, webhook events `checkout.session.completed` and `checkout.session.expired`, keys in the SWA environment variables, never in the repo); what `ICAL_SECRET` is and how to generate it (`openssl rand -base64 32`; changing it breaks the feed URLs given to Booking and Airbnb). Skill `onboarding-new-client`: one free Brevo account per client; the Stripe and `ICAL_SECRET` steps. CHANGELOG, `CLAUDE.md` current state.

- [x] **Team portraits** (outside the cloud run): AI-generated images of fictional people provided by Valérian (`equipe-maelle.jpg`, `equipe-yann.jpg`), in the three demo themes, credited "Image générée par IA, personne fictive" (#34).

## Run 4 (decision of 10 Dec 2026: spec section 16, ADR 0007)

Content editing in `/admin`, replacing Pages CMS. **One stacked PR per group** (J1 → J2 → J3), following `CLAUDE.md` "Unattended (cloud) runs"; Valérian merges the three together (J1 alone leaves the site with no editor). Tests first for every API change. Screenshots at 390 px and 1440 px.

### Group J1 — Schemas describe the editor (`feature/backlog-j1-schemas`)

- [ ] Every field of every collection (`web/src/content.config.ts`, `web/src/lib/schemas.ts`) carries its French label, and help text where `.pages.yml` has one, with `.meta({ title, description })`. Labels come from today's `.pages.yml`.
- [ ] The build writes the JSON Schema of each collection (`z.toJSONSchema`, Zod 4, no new dependency) to `web/dist/admin/schemas.json`, and the same file to `api/` for the API (embedded resource or copied at build; pick the simplest that keeps one source). It also lists each collection's kind (single file or folder of files) and path.
- [ ] A build check fails if a field has no French label or a collection has no schema.
- [ ] Remove `.pages.yml`, `web/scripts/check-pages-config.mjs` and their mentions (CLAUDE.md gotcha, skill `adding-content-collection`, README, `docs/guide-commercant.md` Pages CMS sections, onboarding skill).

### Group J2 — Content API (`feature/backlog-j2-api`)

Skill `creating-api-endpoint`. Every route under `/api/gestion/contenu`, admin role re-checked as in `AdminFunctions.cs`.

- [ ] **GitHub client** behind an interface (`IContentRepository`) with an in-memory fake for tests. Real implementation with `HttpClient`: GitHub App JWT signed with RS256 by the API (`System.Security.Cryptography`, no package), exchanged for an installation token (cached until shortly before it expires); Git Data API for commits (blobs → tree → commit → update ref with the base commit, no force); Contents API for reads; Actions API for the last deploy run.
- [ ] Settings `GITHUB_APP_ID`, `GITHUB_APP_PRIVATE_KEY` (PEM), `GITHUB_REPO` (`owner/name`), `CONTENT_BRANCH`. Missing: editing disabled, `GET` answers `{ "actif": false }`, writes 503. Same pattern as Stripe/Brevo in `ServiceCollectionExtensions.cs`. Add them to `api/local.settings.example.json` without values.
- [ ] `GET /api/gestion/contenu`: collections (from `schemas.json`) with their files, each with its JSON and its blob `sha`, read from `CONTENT_BRANCH`.
- [ ] `PUT /api/gestion/contenu/{collection}/{fichier}` with `{ contenu, sha }`: validated against the collection's JSON Schema by a small in-house validator (types, required, enum, min/max, minLength/maxLength, pattern, `format` date/time/uri, `additionalProperties: false`, arrays); 400 with errors per field path (same shape as the other routes). `sha` differs from the branch's → 409 "Modifié entre-temps, rechargez la page". New file in a folder collection: `sha` null, file name slugified from the French title, 409 if it exists. Commit message `content: <collection>/<fichier> (espace commerçant)`, author the App.
- [ ] `DELETE /api/gestion/contenu/{collection}/{fichier}?sha=` for folder collections only.
- [ ] `POST /api/gestion/contenu/images`: JPEG, PNG or WebP only (checked from the bytes, not the name), ≤ 5 MB after the browser's resize; slugified file name, never overwrites (suffix `-2`, `-3`…); written to `web/src/assets/images/`. Returns `/images/<fichier>` for the content. The image and the content that uses it can go in the same commit (the PUT accepts pending images), so the build never sees a path with no file.
- [ ] Paths: only `web/src/content/**` and `web/src/assets/images/**`, built by the API from the collection and a slug (`[a-z0-9-]`); anything else is refused, tested with `../`, absolute paths and encoded separators.
- [ ] `GET /api/gestion/contenu/publication`: last run of the deploy workflow on `CONTENT_BRANCH`: `en_cours`, `en_ligne` (with time) or `echec`.
- [ ] Tests: validator (each keyword), stale sha → 409, path refusals, role check, disabled mode, JWT built correctly (verified with the test key's public part), commit made of the expected files.

### Group J3 — "Contenu" in the admin (`feature/backlog-j3-admin`)

- [ ] A "Contenu" entry in the admin (next to the request tabs on desktop, in the tab grid on mobile), French only, 48 px targets, mobile first.
- [ ] **Generic form** from the JSON Schema, for every collection, the legal pages included: text (single line or multi-line by length), number (with unit when the label has one, e.g. €), yes/no, date, time, choice list (chips with `aria-pressed` up to 5 options, else a select), lists of objects (add, remove, move up/down), `_fr`/`_en` pairs side by side on desktop and stacked on mobile, photo field (preview, "Changer la photo" → file picker → resized in the browser to 2000 px max with a canvas, JPEG → upload; alt texts fr/en required). Errors under each field (same style as F6), from the browser check and from the API's 400.
- [ ] **Dedicated screens:** opening hours (a week grid: per day, lunch and dinner with start, last arrival, end, covers; closed day toggle) and exceptional closures (date, reason fr/en); announcement banner (texts, link, start and end dates); events (list, add, edit, delete, with photo).
- [ ] **Summary before publishing:** "Publier" first shows the list of changed fields with old → new values in plain words ("Mardi · soir · début : 19:00 → 19:30", "Photo changée", "Plat ajouté : …"), then "Publier" / "Annuler".
- [ ] After publishing: "Publication en cours (environ 2 min)", then "En ligne depuis HH:mm", polled from `/publication`; on failure "La publication a échoué : rien n'a changé sur le site. Appelez Valérian." 409 → "Modifié entre-temps" with a reload button that keeps nothing unsaved silently (warn first).
- [ ] Leaving with unsaved changes asks for confirmation. Editing disabled (`actif: false`) shows a short explanation instead of the forms.
- [ ] `docs/guide-commercant.md`: "Modifier le site" (hours, closures, banner, events, photos, menu), replacing the Pages CMS parts. `docs/deployment.md` and skill `onboarding-new-client`: create the GitHub App (permissions Contents read/write, Actions read, Metadata read; no webhook), install it on the client repo, add it to the bypass list of the content branch's ruleset, set the 4 settings. CHANGELOG, `CLAUDE.md` (stack, layout, gotchas, current state).

**Needs Valérian (not in the cloud run):** create the GitHub App and install it on this repo; replace the classic branch protection of `develop` with an equivalent **ruleset** (PR required, `build` check, no force push or deletion, admins not exempt) whose only bypass actor is the App (classic protection can't let an App push past the required check); put the 4 settings on the dev SWA (`CONTENT_BRANCH=develop`), then do one real edit from the phone and check the commit, the deploy and the change online.

**Later, if merchants ask:** full preview of the site before publishing (SWA Free staging environment, `brouillon` branch).

## Decided, nothing to build

D3 (no self-service editing: "call us"), D4 (refunds in Stripe), D5 (30-minute hold accepted), D6 (blocked nights exported as busy in iCal). See spec section 14.
