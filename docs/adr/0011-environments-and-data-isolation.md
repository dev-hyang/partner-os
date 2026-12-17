# ADR-0011: Separate demo and work instances; one database per instance; workspace tenancy inside

- Status: Accepted. Amended 2026-12-17 by ADR-0021: work content may also leave the laptop as ciphertext only, end-to-end encrypted, into the work instance's own cloud project (mobile companion); credentials never leave it. Amended 2026-12-16 by ADR-0018: the work instance may call a third-party model only through the fail-closed redaction layer and an approved-endpoint list. Work-instance boundary confirmed by the Tech Lead on 2026-12-14: real data may live **only** in local Docker on the company laptop. It never goes to the public repository or to any cloud service, including hosted databases. The `db-work` container binds to 127.0.0.1 only (`compose.yaml`).
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: ADR-0002, ADR-0005, ADR-0010; migration plan `docs/migration/legacy-notion-queue.md`

## Context

Partner OS has two very different uses:

| | Demo (portfolio) | Work (real use) |
|---|---|---|
| Data | Synthetic (ADR-0005) | Employer email, chat, tickets, MR comments (excerpts) |
| Audience | Anyone with the link | The lead, later a few teammates |
| Hosting | Personal laptop, or a public demo host | Employer-approved infrastructure only |
| LLM provider | Any | Employer-approved provider and account only |
| Reset | Often, to a known seed | Never; retention policy applies |

The question was: one database with table prefixes, one database with schemas, or separate databases?

## Decision

1. **Two instances of the same code, each with its own database, credentials and config.** Nothing is shared at runtime.
   - `demo`: seeded from `eval/scenarios` and `seed/demo`, resettable with one command, runnable anywhere. It may later be published as a read-only snapshot.
   - `work`: runs only on employer-approved infrastructure. For now that is only the company laptop, with Postgres in local Docker (`compose.yaml`, profile `work`), and data never leaves the device except to approved services. Sharing it with teammates would require a new ADR and employer approval. Its config (sources, credential references, IdP) lives in its own database and secret store, **never in this repository**.
2. **No table prefixes.** Inside each database, modules keep one schema each (ADR-0002).
3. **Workspace tenancy inside an instance.** Every table carries `workspace_id`, and Postgres row-level security filters by the session's workspace. This prepares the work instance for more than one team; it is *not* the separation between demo and work data.
4. **One-way data flow only.** Code and synthetic data flow from the repository into both instances. Nothing flows from `work` back to the repository or to `demo`, including "anonymized" samples. Lessons learned from real use become new **invented** cases (eval/README "Writing new cases").
5. **Environment guard.** The app refuses to start if `PARTNEROS_ENV=demo` and any non-fixture source is configured, or if `PARTNEROS_ENV=work` and the fixture seed is present. Each instance shows a banner with its environment name.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| **Separate instances + DBs** (chosen) | Strongest isolation; separate credentials, backups and hosts; demo can be public; a demo reset cannot touch real data; matches "employer data stays on employer infra" | Two deployments to run; migrations applied twice (automated, so cheap) |
| Same DB, table prefixes (`demo_`, `work_`) | One server | One credential can read both; easy cross-query mistakes; backups and restores mix public and confidential data; every query and ORM mapping must carry the prefix; the demo can never be hosted publicly while work data shares the server |
| Same DB, schema per environment | Cleaner than prefixes | Same credential, backup and hosting problems as prefixes |
| Same DB, `workspace_id` + RLS only (demo = one workspace) | Elegant; proves multi-tenancy | One bug or misconfigured role leaks confidential data into a public demo; mixes compliance zones |

## Consequences

- Positive: the public demo can never contain employer data by construction, and the work instance can follow employer policy (location, retention, access) without affecting the portfolio.
- Negative: two configs and two databases to maintain. This is mitigated by one `docker compose` profile per instance and migrations applied by the app at startup.
- Follow-ups: the `PARTNEROS_ENV` guard and banner; `seed/demo` plus a reset command; compose profiles `demo` and `work` on different ports and volumes; a backup script for `work` only.

## How we will know it was wrong

Operating two instances blocks progress, which is unlikely at this size. Or the employer provides a hosted platform where `work` must run, which changes only where `work` lives, not this decision.
