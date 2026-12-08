# 0001. Editorial content stored as JSON

Date: 8 Dec 2026 · Status: accepted (lot 2)

## Context

The spec lists content files as YAML (`content/horaires.yml`, …). The API must be the authority for prices, deposits and capacities, so it has to read the same content as the site. No YAML parser is on the list of approved .NET dependencies, and writing one by hand is not reasonable.

## Decision

Content collections are JSON files under `web/src/content/` (one file per entry for collections, one file for singletons such as `site.json` and `horaires.json`). Astro loads them with the `glob` loader and validates them with Zod; Pages CMS edits them with `format: json` (lot 3); the API embeds the same files at build time and reads them with `System.Text.Json` (from lot 4).

## Consequences

- One source of truth for site and API: a price edited in Pages CMS reaches both after the rebuild.
- Field names are the same in Zod, `.pages.yml` and the C# records; a test in `api.Tests` parses every content file to catch drift.
- Merchants never see the format (Pages CMS shows forms), so JSON instead of YAML costs nothing in usability.
- Long texts (legal pages) stay in Markdown; the API does not need them.
