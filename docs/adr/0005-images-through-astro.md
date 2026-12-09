# 0005. Content images go through Astro's image pipeline

Date: 9 Dec 2026 · Status: accepted (backlog group C), to confirm by Valérian

## Context

Event flyers (F13) and the free photos of group F (F2) must load fast on mobile: fixed dimensions, lazy loading and a modern format (AVIF or WebP). Pages CMS put uploaded files in `web/public/images`, and Astro copies `public/` as is: it can't resize or convert those files.

## Decision

- Pages CMS media go to `web/src/assets/images` (`media.input`), and content keeps storing `/images/<file>` (`media.output`), so content files don't change.
- `Photo.astro` maps `/images/<file>` to the file in `src/assets/images` (`import.meta.glob`) and renders `<Picture>`: AVIF and WebP at 400, 800, 1200 and 1600 px (never wider than the original), `width` and `height` from the file, `loading="lazy"` unless the photo is above the fold. A path that names no file fails the build.
- The conversion uses `sharp`, which already comes with Astro: no new dependency.

## Consequences

- Each image is resized at build time. With a few dozen photos this adds seconds to the build, well inside the free GitHub Actions minutes.
- An external image URL isn't allowed in content (it would fail the build): photos must be uploaded through Pages CMS.
- A merchant's upload shows up after the usual 1–3 minute rebuild, as before.
