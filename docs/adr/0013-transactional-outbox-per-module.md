# ADR-0013: A small in-house transactional outbox on EF Core, one outbox table per module

- Status: Accepted (2026-12-14, requirements session)
- Date: 2026-12-14
- Deciders: Tech Lead (to accept in the requirements session); proposed by the S1 build session
- Related: ADR-0002 §3 (in-process integration events with a transactional outbox), ADR-0009, ADR-0014

## Context

- ADR-0002 decides *that* modules publish integration events through a transactional outbox with at-least-once delivery. It does not pick the implementation.
- Each module has its own `DbContext` and its own Postgres schema (ADR-0002 §2, ADR-0014). The outbox row must be written in **the same transaction** as the module's state change, so it has to live in the module's own context.
- S1 runs one process (two briefly during a deploy). Events stay in process; there is no broker.
- Week 1 needs only the table and a dispatcher skeleton. The first real events (for example "signal ingested") arrive in week 2.
- Facts: MassTransit's EF Core outbox is mature, but MassTransit v9 moves to a commercial license (announced 2025), and its outbox assumes its bus. Wolverine brings its own runtime model and code generation. DotNetCore.CAP is MIT-licensed but adds its own tables, dashboard and a broker abstraction.

## Decision

Build a small outbox in `PartnerOs.Persistence` (about 200 lines):

1. **One `outbox_messages` table per module schema**, added with `modelBuilder.AddOutbox()`. A module queues an event with `context.AddIntegrationEvent(...)`; it is saved by the module's own `SaveChanges`, in the same transaction as the state change.
2. **Stable event names, not CLR type names.** Events are registered as `AddIntegrationEvent<T>("name")`. The dispatcher deserializes only registered types, so a row can never make the app load an arbitrary type.
3. **Dispatcher** = one `BackgroundService` that drains every module's outbox in batches of 20, claimed with `SELECT … FOR UPDATE SKIP LOCKED`, so two instances never deliver the same row at the same time.
4. **At-least-once.** Consumers (`IIntegrationEventConsumer<T>`) must be idempotent. A failure increments `attempts` and stores only the exception type (no message text that could echo content, ADR-0009 §6). Rows stop retrying after 5 attempts.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| In-house outbox on EF Core (chosen) | Small and transparent; fits one schema per module; no license or broker; easy to test | We own retries, the dead-letter view and cleanup |
| MassTransit EF outbox | Mature, rich retry and scheduling | Commercial from v9; brings a bus abstraction S1 does not need |
| Wolverine | Strong outbox and durable local queues | Own runtime and conventions; large surface for a portfolio codebase |
| DotNetCore.CAP | Open source; outbox + dashboard | Its own tables and dashboard; built around brokers |

## Consequences

- Positive: the outbox is visible in each module's schema; integration tests prove delivery, idempotent re-dispatch and failure recording.
- Negative: no dead-letter UI yet, and processed rows are never cleaned up.
- Follow-ups: a retention job for processed rows (with the run-log retention job, ADR-0009); a "stuck events" count on `/health`; tracing spans per dispatch (week 2).

## How we will know it was wrong

Delivery needs ordering guarantees per aggregate, cross-process consumers, or delayed redelivery with backoff. Then re-evaluate Wolverine or a broker together with the Temporal question in ADR-0002.
