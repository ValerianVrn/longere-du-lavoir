# 0007. Content edited in /admin, replacing Pages CMS

Date: 10 Dec 2026 · Status: accepted by Valérian (spec section 16), built in backlog run 4

## Context

The merchant edits the content (hours, closures, menu, baskets, events, rooms, announcements, team, credits, legal pages) in Pages CMS, a third-party hosted editor reading `.pages.yml`. It is a second tool next to `/admin`, its access without a GitHub account was never confirmed (spec C4), and the site depends on a small open-source project. The merchant already logs in to `/admin` for bookings.

Content in Cosmos was rejected: pages would need server rendering or browser-side loading (SEO, Lighthouse), and the API would read two sources.

## Decision

- **Git stays the content store** (ADR 0001 unchanged): JSON files in `web/src/content`, images in `web/src/assets/images` (ADR 0005). Pages stay static.
- **`/admin` becomes the editor**, French only, for every collection: a form generated from the content schemas, plus dedicated screens for hours and closures, the announcement banner and events. Before publishing, the merchant sees a summary of the changes (old → new value per field).
- **The Zod schemas are the only description of the content.** Fields carry their French label with `.meta()`; the build emits JSON Schemas (`z.toJSONSchema`, Zod 4) used by the form and by the API. `.pages.yml` and `web/scripts/check-pages-config.mjs` are removed.
- **The API commits through the GitHub API** (Git Data API, one commit per save, ref update guarded by the base sha → 409 when the file changed meanwhile) with a **GitHub App** installed on each client repo (Contents write, Actions read). The API signs the App's JWT itself (RSA in .NET) and uses short-lived installation tokens. The deploy workflow rebuilds and publishes as for any push (about 2 minutes); the admin shows the deploy status from the Actions API.
- The content branch is protected by a ruleset (not classic branch protection, which can't exempt an App from the required check) whose only bypass actor is the App, so edits land without a PR. Code still goes through PRs.
- App settings: `GITHUB_APP_ID`, `GITHUB_APP_PRIVATE_KEY`, `GITHUB_REPO`, `CONTENT_BRANCH`. Without them, editing is turned off and `/admin` says so.

## Consequences

- One tool and one account for the merchant (the SWA login, Microsoft or GitHub: spec C3). No dependency on Pages CMS; GitHub remains the only outside service for content.
- We maintain the editor: forms, image upload (resized in the browser to 2000 px max), conflicts, validation messages. Zod `refine` rules are only checked at build time: a change that passes the API but fails the build shows "Échec" in the admin, and the site stays on its previous version.
- The App's private key is a new secret per site (SWA settings only; revocable from GitHub). A leaked key can rewrite content of the repos the App is installed on, nothing else.
- Demo theme variants (`web/src/demo/*.json`, ADR 0006) stay outside the editor.
- A full preview of the site before publishing (SWA Free staging environment) is possible later; not built now.
