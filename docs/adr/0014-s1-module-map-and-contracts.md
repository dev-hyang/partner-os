# ADR-0014: S1 module map: five modules, one schema each, contracts in separate assemblies

- Status: Accepted (2026-12-14, requirements session). Supersedes the module list in ADR-0002 for S1: "Governance" is split into Access and Audit.
- Date: 2026-12-14
- Deciders: Tech Lead (to accept in the requirements session); proposed by the S1 build session
- Related: ADR-0002, ADR-0003, ADR-0009, ADR-0010, ADR-0011, ADR-0013

## Context

- ADR-0002 names `PartnerOs.Intake` and `PartnerOs.Governance` for S1, and "later the others".
- S1 also needs scan schedules and the run log (ADR-0009), members and versioned settings (ADR-0010), and an audit trail (ADR-0003). These have different owners of change and different retention: run logs are kept 90 days, while audit and settings history are kept much longer.
- Schema names are costly to change once a database holds data, and the work instance (ADR-0011) will hold real data.
- An architecture test must be able to prove that no module reaches into another one's internals.

## Decision

1. **Five S1 modules, each with its own schema and migration history** (`<schema>.__ef_migrations_history`):

   | Project | Schema | Owns |
   |---|---|---|
   | `PartnerOs.Intake` | `intake` | sources, normalization, `Signal` |
   | `PartnerOs.Triage` | `triage` | `Candidate` (later Classification, Relation, Correction) |
   | `PartnerOs.Scheduling` | `scheduling` | `ScanSchedule`, `ScanRun`, `ScanRunSource`, `ScanRunEvent` |
   | `PartnerOs.Access` | `access` | `Member`, `SettingsVersion` (later the authorizer and the policy ceiling) |
   | `PartnerOs.Audit` | `audit` | `AuditEvent` |

   ADR-0002's "Governance" context is split into **Access** and **Audit**. The tool gateway (ADR-0003) will be a Governance module of its own when agents arrive, and it writes audit events through Audit's contract.
2. **Contracts are a separate assembly** (`PartnerOs.<Module>.Contracts`), created only when another module or an adapter needs it. Week 1 has `PartnerOs.Intake.Contracts`: the `ISignalSource` port (ADR-0004) and the seed probe used by the environment guard. A module project may reference another module only through its `.Contracts` assembly.
3. **Inside a module, only the `<Module>Module` registration class is public.** Entities and DbContexts are `internal`; test projects see them through `InternalsVisibleTo`.
4. **No foreign keys across schemas.** A reference to another module's entity is a plain id (for example `Candidate.signal_ids uuid[]`).
5. **Shared code** is kept to `PartnerOs.SharedKernel` (clock, event interfaces, default workspace id; no EF) and `PartnerOs.Persistence` (DbContext wiring, outbox, converters). Neither may reference a module.
6. **Every table carries `workspace_id`** (ADR-0011 §3). Row-level security policies are not in the week 1 migration; they follow when authentication arrives (week 4).

`tests/PartnerOs.Architecture.Tests` enforces points 2, 3 and 5 on the compiled assemblies, on the project files, and per type (NetArchTest).

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Five modules, contracts assemblies (chosen) | Boundaries are checkable at assembly level; retention and change ownership per schema | More projects (7 for S1 code, 8 test projects) |
| Two modules, Intake and Governance, as in ADR-0002 | Fewer projects | Governance mixes schedules, settings and audit with different lifecycles; a larger module |
| Contracts as a namespace inside each module assembly | Fewer projects | Assembly references cannot prove that only the contract is used |

## Consequences

- Positive: an architecture test can prove the boundary, and a schema can move to its own database later without code changes in other modules.
- Negative: more projects and wiring; a cross-module query has to go through a contract or a read model.
- Follow-ups: add `.Contracts` assemblies as modules start talking to each other (week 2: Intake → Triage events); RLS policies with authentication.

## How we will know it was wrong

Most features need to change two modules at once, or contracts grow into copies of the internal models. Then merge the modules that always change together.
