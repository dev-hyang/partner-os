# Partner OS · Status

> Updated **2026-12-14** by the S1 build session · Current: **S1 week 2 of 5 mostly done**; classify and validate wait for a model decision
> Build sessions update this file at each milestone and whenever they hit a blocker. It should fit on one screen.

## Progress

| Slice | Progress | State |
|---|---|---|
| **S1** Intake & Triage | ▓▓▓▓░░░░░░ ~35% | Week 1 ✔. Week 2: ingest, filter, embed/match (fake model), scheduler, run log, eval runner ✔; classify and validate open |
| S4a Team Cadence | ░░░░░░░░░░ 0% | PRD + ADR ✔, starts after S1 |
| S2 Ticket-to-Release | — | Not designed yet |
| S3 Ops Loop | — | Not designed yet |
| S4b Release Review | ░░░░░░░░░░ 0% | PRD ✔, after S3 |

## S1 milestones

| Week | Deliverable | State |
|---|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI | ✔ (GitHub Actions green) |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log backend; first eval run | ◐ all but classify and validate (see below) |
| 3 | Review queue UI; schedules page and run log UI; red-team cases | ☐ |
| 4 | Settings tabs and role-based UI; tuning on hold-out | ☐ |
| 5 | Remaining settings tabs; demo seed and reset; README results; then work-instance pilot | ☐ |

Week 1 skeleton: 5 modules with one schema each (ADR-0014), outbox (ADR-0013), `PARTNEROS_ENV` guard + `/health`, fixture adapter, `scripts/ci.ps1` (commit 2b59cd5).

Week 2 (local CI green, 186 tests; see the week 2 commit):
- **Ingest:** a per-source cursor saved in the same transaction as the signals. Re-polls are idempotent on (source, id, version), and the look-back window applies to a source's first scan only.
- **Filter:** deterministic rules (own message, bot author, auto-reply, bulk mail, noreply sender) that read headers and flags, never the body. Each signal stores its decision and reason. On the golden set the filter drops 9 of 60 and no gold request.
- **Embed and match:** behind `IEmbeddingGenerator`, still a deterministic fake. Vectors are stored as `vector(384)` with an HNSW index (ADR-0008).
- **Scheduler and run log:** Cronos with IANA time zones (DST tested in America/Chicago); missed fires recorded, with one catch-up run; a Postgres advisory lock per source, so an overlapping trigger is recorded as skipped; Polly retries (at most 3); `partial` status when one source fails. `RunEventWriter` accepts structured fields only and redacts error text; a test confirms no body or secret reaches the log. Scan now: `IScanService`, or `PartnerOs.Host scan`.
- **Traces:** an OpenTelemetry span per run, source and step, and every run event carries the trace id. Spans are exported only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.
- **Eval runner:** `tools/PartnerOs.Eval` runs in local CI and on GitHub (summary artifact). The gate "filter keeps every request" is enforced; precision, recall and dedupe are reported; dependency and injection metrics are pending.
- **First eval run (all 60):** request precision 0.843 and recall 1.000 (filter only); dedupe pairwise F1 0 with the fake model at the default threshold, 0.58 at its best threshold.

## Blocked / needs a decision

Each line gives what is blocked → the ask → who → by when.

| Item | Ask | Who | Needed by |
|---|---|---|---|
| Testcontainers cannot reach Docker from Windows: dockerd in WSL listens only on its unix socket | Accepted fallback: local runs use a throwaway DB on the demo server (created and dropped per run). Optional: expose dockerd to Windows (daemon config change in WSL, your call) | Lead | None (CI on GitHub uses Testcontainers) |
| Classify and validate (PRD §5.2 steps 4–5) need an LLM; no ADR picks the provider or model yet. For the work instance ADR-0011 allows only an employer-approved provider | Choose the classifier provider and model (ADR); approve a key in user-secrets, or name a local model | Lead | Week 3 start: the week 2 classify and validate steps move here |
| Embedding model weights (ADR-0008, local ONNX) | Approve the weights folder (proposed `%USERPROFILE%\.partner-os\models`) and the Microsoft.ML.OnnxRuntime package; plan in `docs/benchmarks/embedding-benchmark-proposal.md` | Lead | Week 3, so the model choice and its F1 can be recorded |
| CR-007: the dedupe gate is pairwise accuracy, which passes with dedupe switched off | Accept or reject: gate on pairwise F1 instead | Lead | Before the dedupe gate is enforced |
| Two throwaway verification databases on the demo server (5433), `partneros_verify_w2` and `partneros_verify_w2b`, used for the live `scan` and `/health` checks | OK to run `DROP DATABASE partneros_verify_w2` and `DROP DATABASE partneros_verify_w2b`? They hold only fixture signals and run logs | Lead | Any time |
| UI stack (PRD S1 open question 1) | Confirm React + Vite, or choose Blazor | Lead | Week 3 start |
| Node.js is not installed (needed for a React UI) | Approve the install location, per the global rule | Lead | Week 3 start |

## Next

- Week 3: classify and validate behind an `IChatClient` port with a deterministic fake, plus the per-signal trace and token/cost accounting (once the provider is chosen); review queue UI; schedules page and run log UI, with schedule CRUD + audit, cancel/retry, the failure banner with acknowledgement, and the retention job; red-team cases.
- Then: switch on the eval gates as each step lands; ONNX embedding model once the folder is approved.

## Changes

| Open CRs | CR-007 dedupe gate on F1 (Proposed) |
|---|---|
| Accepted, not built | CR-001 schedules and run log · CR-002 settings and roles · CR-003 instance guard ✔, seed and reset, UI banner · CR-004 Notion importer · CR-005 S4 |

Index: [docs/changes](docs/changes/README.md)

## Environment

- .NET SDK 10.0.404 on Windows ✔. Docker Engine in WSL Ubuntu 24.04 ✔. `dotnet-ef` is a local tool (`dotnet tool restore`).
- Postgres 17 + pgvector: demo at `127.0.0.1:5433` (week 1 and week 2 migrations applied), work at `127.0.0.1:5434` (untouched). Passwords are in `.env`, which is git-ignored.
- Keep an Ubuntu terminal open (`wsl -d Ubuntu-24.04`). Otherwise WSL stops after about a minute and the databases stop with it.
- Remote: `origin` = `git@yanghub:dev-hyang/partner-os.git` (public; personal SSH alias, never the `github.com` host). CI: https://github.com/dev-hyang/partner-os/actions
