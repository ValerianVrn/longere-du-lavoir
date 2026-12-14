# 0004 — Dev environment on Azure

Date: 9 Dec 2026. Status: accepted.

## Context

Valérian wants to try each change on Azure before it reaches production, at €0. Static Web Apps Free allows 10 apps per subscription and 3 preview environments per app; Cosmos DB offers one free-tier account per subscription (1,000 RU/s, 25 GB).

## Decision

- A separate Static Web App per environment (`swa-longere-dev` now, prod later), each with its own app settings (Stripe test keys in dev, live keys in prod). It costs one of the 10 free apps.
- One free-tier Cosmos account in `rg-longere-shared`, with a database per environment (`longere-dev`, later `longere`), each 400 RU/s shared by its containers. The account's total throughput is capped at 1,000 RU/s so RU/s can never be billed.
- GitHub Actions deploys prebuilt output (`dotnet publish`, `astro build`) with the app's deployment token, instead of letting SWA build with Oryx, so .NET 10 and Node versions are ours. The app is not linked to GitHub, so Azure never commits a workflow to the repo.
- The dev copy is noindex (`X-Robots-Tag` header), so it doesn't compete with the real site in search results. Amended 14 Dec 2026: `robots.txt` no longer disallows everything, because that blocked link previews (LinkedIn) and hid the header from crawlers.

## Consequences

- Dev and prod share the free Cosmos account: a third environment would need to fit in the remaining 200 RU/s or go serverless elsewhere (not free).
- Preview environments per PR are not used; a branch is tried with the workflow's manual run, which replaces what's on dev.
- Tearing down dev is deleting `rg-longere-dev`; deleting `rg-longere-shared` also deletes prod data.
