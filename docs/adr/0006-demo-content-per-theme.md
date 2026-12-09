# 0006. Demo content per theme

Date: 9 Dec 2026 · Status: accepted (backlog D1), to confirm by Valérian

## Context

On the demo site, the theme switcher (crêperie, gastro, ferme) only changed colors and fonts, while the mockup also swaps the content: tagline, story, team roles, menu and baskets. A real client's site has one content set and must ship nothing extra. Lighthouse mobile must stay ≥ 90 and switching must not shift the layout.

## Decision

- The base content (Pages CMS collections) is the crêperie variant. The other themes live in `web/src/demo/<theme>.json` (site tagline, house story, team, menu, baskets), outside the collections, so Pages CMS never shows them. They're validated at build time with the same Zod schemas as the collections (moved to `web/src/lib/schemas.ts`).
- When `demo = true`, the pages that differ (home, menu, baskets, basket page) render every variant, each wrapped in `data-variant="<theme>"`. A CSS rule in the page's inline `<style>` hides the variants that don't match `html[data-theme]` (crêperie when no theme is set). The head script already sets `data-theme` before the first paint, so the right variant shows without JavaScript and without a shift.
- The basket island filters its products on the current theme and follows theme changes.
- The API embeds `web/src/demo/*.json` too and knows their baskets only when `DEMO_MODE=true`, so prices stay server-side for demo orders.

## Consequences

- With `demo = false`, `getVariants()` returns the collections only: no `data-variant`, no CSS rule, no extra HTML.
- On the demo site, the home, menu and baskets pages carry about three times the HTML of their variant sections. Measured CLS when loading each theme: 0.001 (crêperie), 0.012 (gastro, webfont swap), 0.002 (ferme).
- Basket lines stored for one theme are hidden when the visitor switches theme (the products of the other theme aren't shown).
- Editing the demo variants means editing JSON in Git, not Pages CMS. That's fine for a demo maintained by Valérian.
