# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- Lot 1 skeleton: solution `longere-du-lavoir.slnx`, Functions API (`api/`, .NET 10 isolated) with `GET /api/health` and a `TENANT_ID` check at startup, xUnit v3 tests (`api.Tests/`), Astro + Tailwind v4 site (`web/`) with theme tokens in `site.config.ts` and `fr`/`en` routing, SWA CLI config (`npm run dev`), `staticwebapp.config.json`.
- Dependabot entries for NuGet and npm; CI checks `dotnet format`.

- `CLAUDE.md` with project guidance for Claude Code.
- `spec.md` (requirements and design), validated mockup in `design/`, project skills in `.claude/skills/`.
- Repository setup: `.gitattributes`, `.editorconfig`, README, changelog, PR template, CI workflow, Dependabot.
- Unattended cloud run setup: working rules and pre-approved dependencies in `CLAUDE.md`, deny rules in `.claude/settings.json`, `scripts/cloud-setup.sh`.

### Changed

- CI runs on every pull request, so stacked PRs get checked.
- `CLAUDE.md`: how to run the Cosmos emulator in a cloud session; gotchas on Docker Hub rate limits and the setup script.
- `spec.md`: decisions of 8 Dec 2026 recorded (section 13), security policy (section 9) validated.
