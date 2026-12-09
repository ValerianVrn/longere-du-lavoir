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

## Decided, nothing to build

D3 (no self-service editing: "call us"), D4 (refunds in Stripe), D5 (30-minute hold accepted), D6 (blocked nights exported as busy in iCal). See spec section 14.
