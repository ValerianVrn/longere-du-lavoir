# 0002. Cosmos DB SDK and Newtonsoft.Json (decision pending)

Date: 8 Dec 2026 · Status: **proposed, waiting for Valérian** (lot 4)

## Context

`Microsoft.Azure.Cosmos` (approved) no longer brings Newtonsoft.Json transitively, but still needs it at runtime: since 3.47 its build fails unless the app references Newtonsoft.Json (≥ 10.0.2) or sets `AzureCosmosDisableNewtonsoftJsonCheck`. With the check disabled and System.Text.Json configured as serializer, `new CosmosClient(...)` still throws `FileNotFoundException: Newtonsoft.Json` (checked against the Linux emulator on 8 Dec 2026). Newtonsoft.Json is not on the pre-approved list in `CLAUDE.md`, and the unattended run may not add it.

## Decision (proposed)

Add `Newtonsoft.Json` (MIT, 13.0.4) to `Directory.Packages.props` and `api/Api.csproj`, remove `AzureCosmosDisableNewtonsoftJsonCheck`, keep System.Text.Json as the serializer (`CosmosSetup.Json`). It's a runtime requirement of an approved package, not a new capability.

Alternative: call the Cosmos REST API with `HttpClient` (signed requests, queries, transactional batch). No new dependency, but a few hundred lines of protocol code to own and test.

## Consequences until decided

- The API uses the in-memory store (`COSMOS_CONNECTION_STRING` empty): everything works locally, data is lost when the host restarts.
- With `COSMOS_CONNECTION_STRING` set, the API refuses to start with a message pointing here.
- `CosmosIntegrationTests` (ETag 412 → 409, transactional batch, tenant isolation, TTL against the emulator) skip with this reason; once Newtonsoft.Json is referenced they run without any other change.
- Lot 8 (going live) depends on this decision.
