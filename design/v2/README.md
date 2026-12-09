# Maquette v2 : bureau et espace commerçant

Validated by Valérian on 9 Dec 2026. Canvas: https://claude.ai/artifact/5Q3bzmZVDUrHBuFVovSjFQ (private to Valérian).

It extends the validated mobile mockup in `design/` (same tokens, fonts, radii, chips, steppers, demo banner; see `design/README.md`) with desktop screens (1440 px, content capped at 1200 px), the new admin at both sizes, and mobile screens that show the run-1 changes of `docs/backlog.md`. As with v1, the `*.dc.html` files are a visual reference to translate into Astro + Tailwind, never to copy. Photos are captioned placeholders.

## Screens

| File | Page | Notes |
| --- | --- | --- |
| `Main.dc.html` | `/` desktop, crêperie | Announcement banner, full navigation, globe + FR \| EN, basket with count, wide hero with an overlapping card (open badge, single primary "Réserver une table"), next event with poster, reviews marked "Avis fictif" |
| `AccueilGastro.dc.html`, `AccueilFerme.dc.html` | `/` desktop, other themes | Same page with each theme's own content (D1) |
| `AccueilMobile.dc.html` | `/` mobile, top of page | Run-1 changes only; the rest of the page stays as in v1 |
| `BureauCarte.dc.html` | `/carte` desktop | Left column: categories with counts, booking button, allergy callout. Right: menu of the day, dishes in two columns |
| `BureauReserver.dc.html`, `ReserverMobile.dc.html` | `/reserver` | Desktop: form left, sticky "Votre demande" recap right. Required fields, inline error, groups callout (accent at 12, "+" disabled), allergy/diet/pregnancy callout, sent screen with "call us" |
| `BureauChambre.dc.html`, `ChambreMobile.dc.html` | `/chambres/[slug]` | Desktop: gallery, two-month calendar, sticky "Votre séjour" card with the guests stepper (1 to capacity) |
| `BureauPanier.dc.html`, `PanierMobile.dc.html` | `/paniers/panier` | Option chips with extra price (sold out = struck through + disabled), separate "Jour de retrait" / "Heure de retrait" blocks, sticky summary |
| `AdminBureau.dc.html` | `/admin` desktop | Vertical tabs with counts (À traiter, Tout, Tables, Chambres, Paniers, Soirées, Devis), opens on **Tout**; period buttons; 4 summary tiles; one table of requests with inline accept/refuse confirmation |
| `AdminMobile.dc.html` | `/admin` mobile | Same features: 2-column grid of tab buttons, cards grouped by day, opens on **À traiter** |

## Decisions validated with the mockup

1. Admin opens on "Tout" (overview) on desktop and on "À traiter" on mobile.
2. Admin period: three buttons, Aujourd'hui / 7 jours / 30 jours (no free date fields). Quote requests show whatever the period.
3. "Marquer comme traitée" acts at once, with a "Remettre à traiter" undo (no confirmation step).
4. Admin desktop summary tiles for today: covers (lunch / dinner), room arrivals, baskets to prepare.
5. Times are written `14:00` everywhere (v1 used `12 h 30`).
6. The desktop header has no filled booking button: each page keeps a single primary action.
7. The demo content invented for v2 (events, Christmas announcements, capacities of Meunier and Pommeraie, product options and extra prices) is accepted as demo content.

## Not drawn (build in the same style)

Room list, basket catalog, agenda, contact and quotes, empty basket, admin login, English pages, the "Fermé aujourd'hui" badge. On the Réserver, Chambre and Panier screens, the theme switcher only changes colours (content per theme is D1, defined by v1's `CONTENT`/`CARTES`/`BASKETS`).
