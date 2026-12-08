# 0002. Cosmos DB SDK and Newtonsoft.Json

Date: 8 Dec 2026 · Status: **accepted** in lot 5 (proposed in lot 4), to confirm by Valérian

## Context

`Microsoft.Azure.Cosmos` (approved) no longer brings Newtonsoft.Json transitively, but still needs it at runtime: since 3.47 its build fails unless the app references Newtonsoft.Json (≥ 10.0.2) or sets `AzureCosmosDisableNewtonsoftJsonCheck`. With the check disabled and System.Text.Json configured as serializer, `new CosmosClient(...)` still throws `FileNotFoundException: Newtonsoft.Json` (checked against the Linux emulator on 8 Dec 2026). Newtonsoft.Json is not on the pre-approved list in `CLAUDE.md`, and the unattended run may not add it.

## Decision

No direct reference to Newtonsoft.Json. `Stripe.net` (approved, added in lot 5) depends on `Newtonsoft.Json` 13.0.3 for every target framework, so the assembly ships with the API. The Cosmos SDK finds it at runtime. System.Text.Json stays the serializer for Cosmos documents (`CosmosSetup.Json`). `AzureCosmosDisableNewtonsoftJsonCheck` stays set: that build check looks for a direct reference only.

Alternatives considered:
- Reference `Newtonsoft.Json` directly: same assembly, one more line to approve. Worth doing if Stripe.net ever drops it.
- Call the Cosmos REST API with `HttpClient`: no dependency, but a few hundred lines of signed-request and batch code to own.

## Consequences

- `CosmosSetup` still checks that Newtonsoft.Json loads and fails at startup with a message pointing here if it doesn't (for example, if Stripe.net is removed).
- `CosmosIntegrationTests` run against the emulator: ETag conflict (412 → 409), transactional batch, tenant isolation, TTL settings. Checked on 8 Dec 2026: 5 passed.
- The emulator (vnext-preview) doesn't delete expired documents. `Ttl_is_enabled_on_containers_and_written_on_documents` checks our side (container TTL on, `ttl` on each document); the deletion test runs only with `COSMOS_TEST_TTL=true` against a real account.
- Removing Stripe.net from the API means adding `Newtonsoft.Json` explicitly.
