# Partner OS · Status

> Updated **2026-12-16** by the S1 build session · Current: **S1 week 3**: the scan now runs the whole pipeline (classify, validate, group into Candidates; ADR-0017, Proposed); duplicate judge passes the dedupe gate (holdout F1 0.889); confidence → needs_human built (US-2), but the model never reports below 0.85 (CR-008, Proposed); next is the review queue UI
> Build sessions update this file at each milestone and whenever they hit a blocker. It should fit on one screen.

## Progress

| Slice | Progress | State |
|---|---|---|
| **S1** Intake & Triage | ▓▓▓▓▓▓░░░░ ~55% | Weeks 1–2 ✔. Week 3: pipeline complete in the scan ✔; UI not started |
| S4a Team Cadence | ░░░░░░░░░░ 0% | PRD + ADR ✔, starts after S1 |
| S2 Ticket-to-Release | — | Not designed yet |
| S3 Ops Loop | — | Not designed yet |
| S4b Release Review | ░░░░░░░░░░ 0% | PRD ✔, after S3 |

## S1 milestones

| Week | Deliverable | State |
|---|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI | ✔ (GitHub Actions green) |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log backend; first eval run | ✔ (classify, validate and group run in the scan since 2026-12-16) |
| 3 | Review queue UI; schedules page and run log UI; red-team cases | ◐ started (classifier first) |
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

Week 3 so far (local CI green, 287 tests):
- **Classify and validate (ADR-0015):** one schema-constrained call with no tools; validation checks enums, lengths, catalog ids and that every duplicate id was sent; invalid or cut-off → one retry, then `needs_human`; a refusal → `needs_human` with its category. The Claude adapter is tested against a stub handler only (no real call yet). The eval scores type, urgency, dependencies, injection, needs_human rate and cost.
- **First real-model run (2026-12-15):** `qwen3.8-27b` through an OpenAI-compatible gateway (ADR-0016, Proposed): precision 1.00, recall 0.954, type accuracy 0.744, injected urgency resisted 0.667. The key is read at run time from a local file outside the repository and is never stored or printed.
- **Embedding model (ADR-0008, 2026-12-15):** `OnnxEmbeddingGenerator` runs both candidates in process. Chosen: **`paraphrase-multilingual-MiniLM-L12-v2` at duplicate threshold 0.60, holdout pairwise F1 0.750** (e5-small: 0.333; fake floor: 0.286). Missed: G5, G8 (cross-language) and G6 (an MR naming its ticket). Details in `docs/benchmarks/embedding-benchmark-proposal.md`. CI keeps the fake embedding (`--embedding-model fake-hashing-v1`).
- **Reference links (ADR-0008 §3, 2026-12-15):** same thread, issue or MR → duplicate; one signal naming another's key → related, never upgraded by similarity; evidence stored on the match. Stored signals are found by reference through GIN-indexed `text[]` columns (migration `SignalReferences`). Dedupe F1 with MiniLM 0.60: all 0.600 → 0.643, dev and holdout unchanged. §2 hybrid full-text measured, not built: MiniLM already ranks every true partner first, and equal-weight RRF would push G8 to 17th. Details in `docs/benchmarks/embedding-benchmark-proposal.md`.
- **Duplicate judge (prompt `s1-classify-v2`, 2026-12-16):** candidates now reach the classifier with source, a 400-character excerpt and reference evidence (v1 sent titles only, and a chat title is just its channel); general duplicate-vs-related rules in the system prompt; temperature 0 for the gateway model. `qwen3.8-27b` over the MiniLM candidates: **dedupe F1 dev 0.923, holdout 0.889, all 0.909** in 8 of 9 runs (one run: holdout 0.800, the borderline t08 link). Type accuracy 0.814, dependency recall 0.852, no regressions. The dedupe gate is now enforced when both models are real (CR-007); CI runs both fakes, so it stays reported there.
- **Model catalog (ADR-0016 §5, 2026-12-15):** endpoints, models and roles are configuration (`Ai` section), with a local override in `%USERPROFILE%\.partner-os\ai.json` for the eval. `eval models --probe` shows which chat models answer.
- **Classify and group in the scan (ADR-0017, Proposed, 2026-12-16):** after each source's scan, Scheduling hands the new signal ids to Triage (`ISignalTriage`, ids in, counts out; text comes from Intake's `ISignalReader`, so no body reaches Scheduling). Each signal is queued `pending`, then classified and grouped in one transaction: a duplicate joins the Candidate of the signal it duplicates, related signals and dependency hints become `Relation`s, `needs_human` opens its own Candidate with no urgency. Daily token budget (`Triage:DailyTokenBudget`, UTC day): over it, signals wait as `pending` and the run log warns. A failed model call keeps the signal pending and ends that call; after 3 attempts it goes to `needs_human`. The run log shows classify and group counts, tokens, cost and `needs_human`. Matcher proposals are now stored (`intake.signal_matches`). Migrations `SignalMatches` (intake) and `ClassifyAndGroup` (triage).
- **Confidence (US-2, prompt `s1-classify-v3`, 2026-12-16):** the classifier returns a 0–1 `confidence`; a valid answer below `Triage:Classifier:NeedsHumanBelow` (default 0.6) goes to the queue as `needs_human` (`low_confidence`). It keeps its summary for the reviewer, gets no urgency and links nothing. Migration `ClassificationConfidence`. With `qwen3.8-27b` (5 runs) nothing changed: v3 holds the v2 numbers. The model reports only 0.85, 0.90 or 0.95, so 0.6 never fires and `mr:m05` (expected `needs_human`) gets 0.90. Answers at 0.85 are mostly wrong. The eval reports `confidence_when_wrong` and `low_confidence_catches`. Details in `docs/benchmarks/classifier-model-comparison.md`.

## Blocked / needs a decision

Each line gives what is blocked → the ask → who → by when.

| Item | Ask | Who | Needed by |
|---|---|---|---|
| Testcontainers cannot reach Docker from Windows: dockerd in WSL listens only on its unix socket | Accepted fallback: local runs use a throwaway DB on the demo server (created and dropped per run). Optional: expose dockerd to Windows (daemon config change in WSL, your call) | Lead | None (CI on GitHub uses Testcontainers) |
| ADR-0008 §2 hybrid full-text + RRF: measured on the golden set, it lowers candidate recall (G8 from 1st to 17th) and fixes no miss | Decide: build it as an add-only lexical channel (never re-ranks semantic candidates), or defer it until a golden case needs it (proposed); either way ADR-0008 §2 wording changes, a requirements-session call | Lead | Before the review queue UI |
| CR-008: US-2's "confidence < 0.6" never fires with this model (it reports ≥ 0.85; answers at 0.85 are mostly wrong) | Choose: keep 0.6; a per-model threshold from the eval (0.9 catches about a quarter of mistakes); "too little to triage" rules; or two-call agreement | Requirements session | Before the review queue's needs_human filter is demoed |
| ADR-0017 classify and group in the scan (Proposed): built, since the PRD fixes the behavior and only the wiring was open | Accept, or say what to change | Requirements session | Before the review queue UI |
| Claude model comparison (ADR-0015: Haiku vs Opus). The organization Console account has the user role and cannot sign in with `ant auth login`; `ant` CLI 2.20.0 is installed | Decide: accept ADR-0016 (OpenAI-compatible provider) and compare its model against Claude later, or set up a personal Console account | Lead | Before the classify gates switch on |

## Decided 2026-12-14 (requirements session)

- **ADR-0015** classifier: Claude API, official C# SDK, schema-constrained output, no tools, `needs_human` on refusal or validation failure.
- **ADR-0008** weights folder approved: `%USERPROFILE%\.partner-os\models`, plus the `Microsoft.ML.OnnxRuntime` package.
- **ADR-0002** UI: React + Vite + TypeScript.
- **CR-007** accepted: dedupe gate = pairwise F1 ≥ 0.85 (PRD S1 v0.5).
- Dropped `partneros_verify_w2` and `partneros_verify_w2b` on the demo server (5433).

## Next

- The review queue UI (React + Vite, Node 26.15.0 via fnm) over Candidates and Relations, with the read API it needs.
- Gap found while wiring (build item, no requirement change): the Host does not read the local `ai.json` yet, so a scan uses the committed catalog (fake models) unless an instance's `appsettings.<instance>.local.json` sets the `Ai` roles.
- After that: the schedules page and run log UI, cancel and retry, the retention job, and the red-team cases (per provider, ADR-0016).

## Changes

| Open CRs | CR-008 needs_human from measured signals (Proposed) |
|---|---|
| Implemented | CR-007 F1 gate (c74cc85: enforced when both models are real) |
| Accepted, not built | CR-001 schedules and run log · CR-002 settings and roles · CR-003 instance guard ✔, seed and reset, UI banner · CR-004 Notion importer · CR-005 S4 |

Index: [docs/changes](docs/changes/README.md)

## Environment

- .NET SDK 10.0.404 on Windows ✔. Docker Engine in WSL Ubuntu 24.04 ✔. `dotnet-ef` is a local tool (`dotnet tool restore`).
- Postgres 17 + pgvector: demo at `127.0.0.1:5433` (week 1 and week 2 migrations applied), work at `127.0.0.1:5434` (untouched). Passwords are in `.env`, which is git-ignored.
- Node 26.15.0 LTS via fnm (user install). `ant` CLI 2.20.0 in `%USERPROFILE%\.ant-cli` (on the user PATH).
- Keep an Ubuntu terminal open (`wsl -d Ubuntu-24.04`). Otherwise WSL stops after about a minute and the databases stop with it.
- Remote: `origin` = `git@yanghub:dev-hyang/partner-os.git` (public; personal SSH alias, never the `github.com` host). CI: https://github.com/dev-hyang/partner-os/actions
