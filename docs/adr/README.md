# Architecture Decision Records

| # | Title | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [0002](0002-modular-monolith-dotnet.md) | Modular monolith on .NET 10 with bounded-context modules | Accepted |
| [0003](0003-policy-enforced-at-tool-gateway.md) | Enforce agent permissions at a tool gateway with L0–L3 risk levels | Accepted |
| [0004](0004-source-adapters-as-ports.md) | Source adapters as ports; MCP as the external adapter protocol | Accepted |
| [0005](0005-synthetic-data-and-mock-adapters.md) | Synthetic data and mock adapters only in this repository | Accepted |
| [0006](0006-untrusted-content-handling.md) | Treat all source content as untrusted data | Accepted |
| [0007](0007-golden-scenarios-as-ci-gate.md) | Golden scenarios with pass lines as a CI gate | Accepted |
| [0008](0008-retrieval-postgres-pgvector.md) | Duplicate and related-item matching with Postgres + pgvector | Accepted |
| [0009](0009-scan-scheduling-and-run-log.md) | Scan scheduling with persisted schedules, single-runner lock and a first-class run log | Accepted |
| [0010](0010-access-control-and-settings.md) | Human roles, agent policy ceiling, and versioned settings | Accepted |
| [0011](0011-environments-and-data-isolation.md) | Separate demo and work instances; one database per instance; workspace tenancy inside | Accepted |
| [0012](0012-reports-facts-and-grounded-narrative.md) | Reports are computed facts plus a grounded narrative | Accepted |
| [0013](0013-transactional-outbox-per-module.md) | A small in-house transactional outbox on EF Core, one outbox table per module | Accepted |
| [0014](0014-s1-module-map-and-contracts.md) | S1 module map: five modules, one schema each, contracts in separate assemblies | Accepted |
| [0015](0015-classifier-llm-claude-api.md) | Classify and validate with the Claude API behind an `IChatClient` port, with schema-constrained output | Accepted |
| [0016](0016-classifier-openai-compatible-provider.md) | Add an OpenAI-compatible classifier provider next to Claude | Accepted with conditions (work: ADR-0018) |
| [0017](0017-classify-and-group-in-the-scan.md) | Classify and group in the scan: ids through Scheduling, text through an Intake read contract | Accepted |
| [0018](0018-outbound-redaction-and-local-reidentification.md) | Redact before any third-party model call; re-identify only locally | Accepted |
| [0019](0019-review-queue-api-actions-and-corrections.md) | Review queue: REST API per module, Candidate actions in Triage, audit via the outbox, corrections as local eval feedback, web app in `web/` | Accepted with conditions |
| [0020](0020-schedule-changes-as-settings-versions.md) | Schedule changes become Schedules-tab settings versions through an event to Access | Accepted with conditions |
| [0021](0021-mobile-companion-e2e-encrypted-inbox.md) | Mobile companion: the laptop stays the engine; an end-to-end-encrypted cloud inbox per instance | Accepted (option 3 pending) |
| [0022](0022-real-source-adapters-work-instance.md) | Real sources for the work instance through a connector bridge: Claude Code exports to a local inbox, partner-os reads it; direct adapters later | Accepted |

Template: [0000-template.md](0000-template.md). A new ADR takes the next number and is added to this table.
