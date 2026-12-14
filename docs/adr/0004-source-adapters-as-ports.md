# ADR-0004: Source adapters as ports; MCP as the external adapter protocol

- Status: Accepted
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5.1; ADR-0003, ADR-0005

## Context

S1 reads from email, chat, an issue tracker, merge requests and a service catalog. The current `/partner` already talks to real systems through about a dozen MCP servers and connectors. The public repository must run on synthetic data (ADR-0005), while a private deployment could connect to real sources. A later slice (S2) needs the same systems for writes.

## Decision

1. The Intake module defines a **port**, `ISignalSource`, with operations `PollAsync(cursor)` → `(signals, nextCursor)` and `GetAsync(id)`. Signals are normalized to the `Signal` model with provenance.
2. **Adapters** implement the port:
   - `FixtureSource` (this repository): reads JSON fixtures shaped like each real system's payload.
   - `McpSource` (optional, private): wraps an MCP client for a real system. Its calls go through the Tool Gateway (ADR-0003) as L0 reads.
3. Cursors are persisted per source. Ingest is idempotent on `(source, sourceId, version)`.
4. The adapter maps fields only. It does **no** interpretation of content, which keeps untrusted text out of control paths (ADR-0006).

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Port + fixture / MCP adapters (chosen) | Same pipeline for demo and private use; reuses the existing MCP ecosystem; easy to test | Two adapter families to keep aligned |
| Direct REST clients per system | Full control | Re-implements what MCP servers already provide |
| Hard-wired MCP only | Less code | Cannot run publicly without real accounts |

## Consequences

- Positive: the demo is fully reproducible, and the evaluation runs offline in CI.
- Negative: fixtures can drift from real payload shapes. This is mitigated by contract tests that validate the fixtures against recorded schemas (synthetic).
- Follow-up: in P1 of the roadmap, Partner OS also *exposes* its own MCP server (for example "search triaged items"), which is a separate decision.

## How we will know it was wrong

Real sources need push semantics (webhooks) for latency, or a source's MCP server lacks the fields triage needs.
