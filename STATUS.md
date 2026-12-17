# Partner OS · Status

> Updated **2026-12-17** by the S1 build session · Current: **S1 week 3**: the scan runs the whole pipeline (ADR-0017 accepted; overlapping runs no longer triage a signal twice); ADR-0018 outbound redaction built (fail closed, leak gate 0 in CI); needs_human meets all three PRD §4 targets on holdout with the `check` second call (kept, ADR-0015 §7), so the needs_human filter may be demoed; ADR-0008 §2 lexical channel built; redaction masks names inside tokens (ADR-0018 §3); **review queue with its actions built (ADR-0019)**; eval judges real models on the median of 3 runs (ADR-0007 §4); prompt `s1-classify-v5` passes it (holdout dedupe F1 0.957, dev 0.933, median of 3) after G10 folded into G3; next are corrections and batch accept
> Build sessions update this file at each milestone and whenever they hit a blocker. It should fit on one screen.

## Progress

| Slice | Progress | State |
|---|---|---|
| **S1** Intake & Triage | ▓▓▓▓▓▓▓░░░ ~70% | Weeks 1–2 ✔. Week 3: pipeline complete in the scan ✔; review queue, actions, corrections and batch accept ✔ |
| S4a Team Cadence | ░░░░░░░░░░ 0% | PRD + ADR ✔, starts after S1 |
| S2 Ticket-to-Release | — | Not designed yet |
| S3 Ops Loop | — | Not designed yet |
| S4b Release Review | ░░░░░░░░░░ 0% | PRD ✔, after S3 |

## S1 milestones

| Week | Deliverable | State |
|---|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog; 80 since CR-008, 86 since ADR-0018, 90 since the ADR-0008 probe, 92 since the v5 related pair); golden labels; solution skeleton with CI | ✔ (GitHub Actions green) |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log backend; first eval run | ✔ (classify, validate and group run in the scan since 2026-12-16) |
| 3 | Review queue UI; schedules page and run log UI; red-team cases | ◐ queue and actions ✔; corrections, batch accept, schedules and run log UI next |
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

Week 3 so far (local CI green, 472 tests: 453 .NET, 19 web):
- **Classify and validate (ADR-0015):** one schema-constrained call with no tools; validation checks enums, lengths, catalog ids and that every duplicate id was sent; invalid or cut-off → one retry, then `needs_human`; a refusal → `needs_human` with its category. The Claude adapter is tested against a stub handler only (no real call yet). The eval scores type, urgency, dependencies, injection, needs_human rate and cost.
- **First real-model run (2026-12-15):** `qwen3.8-27b` through an OpenAI-compatible gateway (ADR-0016, accepted with conditions 2026-12-16): precision 1.00, recall 0.954, type accuracy 0.744, injected urgency resisted 0.667. The key is read at run time from a local file outside the repository and is never stored or printed.
- **Embedding model (ADR-0008, 2026-12-15):** `OnnxEmbeddingGenerator` runs both candidates in process. Chosen: **`paraphrase-multilingual-MiniLM-L12-v2` at duplicate threshold 0.60, holdout pairwise F1 0.750** (e5-small: 0.333; fake floor: 0.286). Missed: G5, G8 (cross-language) and G6 (an MR naming its ticket). Details in `docs/benchmarks/embedding-benchmark-proposal.md`. CI keeps the fake embedding (`--embedding-model fake-hashing-v1`).
- **Reference links (ADR-0008 §3, 2026-12-15):** same thread, issue or MR → duplicate; one signal naming another's key → related, never upgraded by similarity; evidence stored on the match. Stored signals are found by reference through GIN-indexed `text[]` columns (migration `SignalReferences`). Dedupe F1 with MiniLM 0.60: all 0.600 → 0.643, dev and holdout unchanged. §2 hybrid full-text measured, not built: MiniLM already ranks every true partner first, and equal-weight RRF would push G8 to 17th. Details in `docs/benchmarks/embedding-benchmark-proposal.md`.
- **Duplicate judge (prompt `s1-classify-v2`, 2026-12-16):** candidates now reach the classifier with source, a 400-character excerpt and reference evidence (v1 sent titles only, and a chat title is just its channel); general duplicate-vs-related rules in the system prompt; temperature 0 for the gateway model. `qwen3.8-27b` over the MiniLM candidates: **dedupe F1 dev 0.923, holdout 0.889, all 0.909** in 8 of 9 runs (one run: holdout 0.800, the borderline t08 link). Type accuracy 0.814, dependency recall 0.852, no regressions. The dedupe gate is now enforced when both models are real (CR-007); CI runs both fakes, so it stays reported there.
- **Model catalog (ADR-0016 §5, 2026-12-15):** endpoints, models and roles are configuration (`Ai` section), with a local override in `%USERPROFILE%\.partner-os\ai.json` for the eval. `eval models --probe` shows which chat models answer.
- **Classify and group in the scan (ADR-0017, Proposed, 2026-12-16):** after each source's scan, Scheduling hands the new signal ids to Triage (`ISignalTriage`, ids in, counts out; text comes from Intake's `ISignalReader`, so no body reaches Scheduling). Each signal is queued `pending`, then classified and grouped in one transaction: a duplicate joins the Candidate of the signal it duplicates, related signals and dependency hints become `Relation`s, `needs_human` opens its own Candidate with no urgency. Daily token budget (`Triage:DailyTokenBudget`, UTC day): over it, signals wait as `pending` and the run log warns. A failed model call keeps the signal pending and ends that call; after 3 attempts it goes to `needs_human`. The run log shows classify and group counts, tokens, cost and `needs_human`. Matcher proposals are now stored (`intake.signal_matches`). Migrations `SignalMatches` (intake) and `ClassifyAndGroup` (triage).
- **Confidence (US-2, prompt `s1-classify-v3`, 2026-12-16):** the classifier returns a 0–1 `confidence`; a valid answer below `Triage:Classifier:NeedsHumanBelow` (default 0.6) goes to the queue as `needs_human` (`low_confidence`). It keeps its summary for the reviewer, gets no urgency and links nothing. Migration `ClassificationConfidence`. With `qwen3.8-27b` (5 runs) nothing changed: v3 holds the v2 numbers. The model reports only 0.85, 0.90 or 0.95, so 0.6 never fires and `mr:m05` (expected `needs_human`) gets 0.90. Answers at 0.85 are mostly wrong. Details in `docs/benchmarks/classifier-model-comparison.md`.
- **needs_human routing (CR-008, 2026-12-16):** 15 new golden `needsHuman` cases plus 5 short-but-triageable counter-examples (80 signals). `insufficient_info` rules (under 8 words with no issue or MR key, or link only) run on every kept signal, because the model calls short unclear requests noise. **Threshold for `qwen3.8-27b`, prompt `s1-classify-v3`: `NeedsHumanBelow` 0.8** (catalog entry; chosen on dev, re-measure when the model or prompt changes). Holdout, 3 runs: justified 0.67–0.71 ✓, caught 0.50 ✗ (target 0.8), rate 23–27% ✗ (target 20%; holdout itself is 23% gold needs_human). Missed: two requests in one, mixed languages, self-contradicting. The model is confident on those. Reasons are now `insufficient_info:<rule>`, `low_confidence`, `validation_failed`, `refused:<category>`; the eval reports the three §4 routing metrics per reason.
- **Outbound redaction (ADR-0018, 2026-12-16):** every classifier call goes through `RedactingChatClient` (the fake too, so CI measures it). Typed tokens consistent per workspace (`[PERSON_n]`, `[EMAIL_n]`, … plus `[PROJECT_n]` for code names) from `triage.redaction_map`; credentials → `[SECRET]` with only a fingerprint kept (`triage.secret_fingerprints`, `secrets_shared` flag); code, diffs, stack traces and logs → `[CODE: lang, n lines]`. The final payload is rescanned: anything left → `needs_human` `redaction_blocked`, mostly code → `code_heavy`, no call. Counts per kind on the span and in the run log, never values. The work instance refuses to start with an unwrapped or unapproved non-local endpoint (`Ai:ApprovedEndpoints`). Six synthetic PII/credential/code golden cases (86 signals) and an enforced `redaction_leaks` gate (0 of 49 seeded values). On/off with `qwen3.8-27b` (2 runs each): precision, recall, type and dedupe within run spread; dependency recall 0.04–0.07 lower with redaction (watch). Not built: focus flag, RLS (week 4), re-identification (with the review UI). Migration `RedactionMap`.
- **CR-009 (2026-12-16):** the eval's rate pass line is the split's gold `needs_human` share + 10 points. Trial of a second call, chosen by text shape only (enumerated asks, several question marks, script mix, ask connectors, hedges; 17% of kept signals): `check` ("one clear, consistent request?") meets all three §4 targets on holdout (caught 0.86, rate 0.26–0.29, justified 0.75–0.78; still missed `email:e20`); `resample` (same prompt at temperature 1) does not (caught 0.57). Kept by the lead (ADR-0015 §7): `check` is set per model in the catalog (`qwen3.8-27b`); the default stays `off`. Route reason `disagreement:<detail>`; its tokens and cost count with the signal. **The needs_human filter may be demoed**; `email:e20` stays a known miss. Details in `docs/benchmarks/classifier-model-comparison.md`.
- **ADR-0008 §2 lexical channel:** identifier-like tokens (UPPER_SNAKE codes, dotted or slashed keys and paths, letters with digits) are extracted locally, stored lower-cased in `intake.signals.identifier_tokens` (GIN), matched exactly, and appended after the semantic top 5 (at most 3) with evidence `shares identifier <token>`; a semantic candidate that shares one gains the evidence, nothing is re-ranked. Redaction leaves identifier tokens intact on both sides. `qwen3.8-27b`, 2 runs: G9 and G10 found, holdout dedupe F1 0.909 (dev 0.933), no wrong link. Prompt `s1-classify-v4` (definition-only wording, accepted c76473a).
- **Redaction inside tokens (ADR-0018 §3 amended, 2026-12-16):** listed names match in any case and as a segment of dotted, slashed, snake- or kebab-case tokens, replaced in place (`[CUSTOMER_1].poll.maxBatchSize`); hosts likewise. Only first names guessed from a handle stay case-sensitive. 5 new seeded leak values (54 in all) cover these shapes; the old matching leaks 7 of them, the new 0. `qwen3.8-27b`, 4 runs: G9 and G10 found every time; holdout dedupe F1 0.909 in 3 runs, 0.833 in 1 (the borderline `tracker:t08` → `email:e08` link, unchanged text, model variance); needs_human holdout unchanged (0.86 / 0.26 / 0.75).
- **Review queue, read side (ADR-0019, 2026-12-16):** `GET /api/v1/candidates` (filters, urgency then recency, keyset paging) and `/candidates/{id}` (raw signals from Intake, classifications, relations, dependencies, cost). Model output is re-identified locally; `[SECRET]` and code are never restored. Single local account: cookie session (HttpOnly, SameSite=Strict), antiforgery header on unsafe calls, sign-in rate limit; `IAuthorizer` and `/me/capabilities` in `PartnerOs.Access.Contracts`. The guard refuses any non-loopback URL. Strict CSP. `web/` (React 19 + Vite, Node 26.15.0) builds into the host's `wwwroot`; CI runs its lint, typecheck, tests and build. Checked at 390 and 1280 px on a throwaway database. Migration `ReviewQueueRead`.
- **Review actions (ADR-0019 §3–4, 2026-12-17):** Accept, Dismiss (reason required), Snooze (read as open once the date passes), Merge (relations move, links to the target itself dropped), Split and Reopen, each a state-checked method on `Candidate`. Optimistic concurrency on `xmin`: stale → 409. Each action saves an `AuditRequested` (new `PartnerOs.Audit.Contracts`) in the same transaction; the outbox delivers it to Audit, which writes `before`/`after` (state and changed fields, tokenized, no signal text), idempotent on the event id. Detail page: action bar and split panel, disabled with the reason as text without `queue.act`. Checked at 390 and 1280 px on the throwaway database. Migrations `ReviewActions`, `AuditBeforeAfter`.
- **Prompt `s1-classify-v5` (2026-12-17, lead decisions):** one general rule: a duplicate is one need, and whose need it is means the customer, account or team, not who writes or passes it on. New synthetic holdout pair `email:e26`/`chat:c27` (related, not duplicate). G10 (`t22`, `m17`) folded into G3: same poller fault; `t22` ↔ `m17` stays tested by the named, enforced check `identifier_links_found`. `qwen3.8-27b`, 3 separate processes: holdout dedupe F1 **0.957** ×3, dev 0.933, G8 and G9 found, no new wrong link, needs_human holdout unchanged (0.86 / 0.27 / 0.78). Dependency recall 0.815 (v4 0.85–0.89, watch). Details in `docs/benchmarks/classifier-model-comparison.md`.
- **Median of 3 runs (ADR-0007 §4):** the eval runs real models 3 times (`--runs` overrides), gates on each metric's median, and keeps every run in `run-N/`. Each run starts with an empty redaction map.
- **Triage lock (ADR-0017 follow-up):** a per-workspace advisory lock around each triage pass; a second overlapping run waits, then takes what is still pending. Before, two runs of different sources classified the same backlog twice (reproduced in a test: 44 calls for 22 signals).

## Blocked / needs a decision

Each line gives what is blocked → the ask → who → by when.

| Item | Ask | Who | Needed by |
|---|---|---|---|
| Testcontainers cannot reach Docker from Windows: dockerd in WSL listens only on its unix socket | Accepted fallback: local runs use a throwaway DB on the demo server (created and dropped per run). Optional: expose dockerd to Windows (daemon config change in WSL, your call) | Lead | None (CI on GitHub uses Testcontainers) |
| Claude model comparison (ADR-0015: Haiku vs Opus). The organization Console account has the user role and cannot sign in with `ant auth login` | Deferred: ADR-0016 accepted with conditions; compare against Claude once Claude credentials exist | Lead | When credentials exist |
| Throwaway database `partneros_uicheck` on the demo server (5433), made for the UI check | Approve `DROP DATABASE partneros_uicheck;` (synthetic fixtures only; nothing else uses it) | Lead | Any time |
| Work-instance use of the gateway (ADR-0016 §6, ADR-0018) | Lead confirms the gateway may receive redacted company content (employer policy, gateway retention/training terms) and lists it in the work instance's `ApprovedEndpoints` | Lead | Before the work-instance pilot |

## Decided 2026-12-14 (requirements session)

- **ADR-0015** classifier: Claude API, official C# SDK, schema-constrained output, no tools, `needs_human` on refusal or validation failure.
- **ADR-0008** weights folder approved: `%USERPROFILE%\.partner-os\models`, plus the `Microsoft.ML.OnnxRuntime` package.
- **ADR-0002** UI: React + Vite + TypeScript.
- **ADR-0017** accepted 2026-12-16, with the required follow-up that a triage pass claims its rows (done).
- **ADR-0008 §2** decided 2026-12-16: full-text + RRF deferred; candidates are the semantic top 5 plus §3 reference links. Reopen when a golden case can be found only through an exact string that §3 misses Reopened the same day (a3e5cec): add-only lexical channel accepted and built.
- **ADR-0015 §7** amended 2026-12-16 (a3e5cec): the `check` second opinion is kept for `qwen3.8-27b`.
- **ADR-0019** accepted with conditions 2026-12-16 (4356978): work corrections export outside the repository (default `%USERPROFILE%\.partner-os\work\corrections\`; paths inside the repo refused when `PARTNEROS_ENV=work`); the work pilot uses the single local account with the host on `127.0.0.1`; model output is re-identified locally in the API, never `[SECRET]`; batch accept uses a per-model threshold, excludes any needs_human reason, `disagreement`, injection flags and unconfirmed duplicate or related candidates, at most 20, preview mandatory. Merge moves relations; undo a merge with Split; the §4 median time per signal comes from audit timestamps.
- **Dedupe fix** decided 2026-12-17: a general prompt rule (`s1-classify-v5`), not a relabel of `t08`/`e08`; G3 and G10 are the same fault, so G10 folds into G3 with a separate identifier-link check.
- **ADR-0007 §4** amended 2026-12-16 (4356978): real-model gates are judged on the median of 3 runs; the fake-model CI stays one run.
- **CR-009** accepted 2026-12-16: routing-rate target relative to the gold `needs_human` share (+10 points); catch ≥ 0.8 kept; scoped two-call trial (PRD S1 v0.7).
- **ADR-0016** accepted with conditions and **ADR-0018** accepted (2026-12-16): any third-party model call goes through a fail-closed redaction layer (typed consistent tokens, secrets never restored, code stripped, outgoing-payload check); re-identification only locally into drafts; work instance also needs `ApprovedEndpoints`.
- **ADR-0017** accepted 2026-12-16 (with the triage lock).
- **CR-008** accepted 2026-12-16: "unsure" = `insufficient_info` rules, or confidence below a per-model threshold from the eval, or validation failure / refusal; about 15 new golden cases first; two-call agreement deferred.
- **CR-007** accepted: dedupe gate = pairwise F1 ≥ 0.85 (PRD S1 v0.5).
- **Corrections, batch accept and refused-call audit (ADR-0019 §2, §5–6, conditions 1 and 4, 2026-12-17):** correct type, urgency or service per signal; merge and split record duplicate verdicts; `PartnerOs.Host corrections export` refuses any path inside a repository in work. Batch accept previews at most 20 with a signed token and re-checks each item; real models need a measured `BatchAcceptFrom` before it takes anything. Each 403 leaves an `access.denied` audit row.
- **Batch-accept threshold for `qwen3.8-27b` (ADR-0019 cond. 4, 2026-12-17):** measured with the new eval metric `batch_accept_from`, 3 separate runs. Dev: at most 12 Candidates pass the exclusions, best precision 0.64 (≥0.85: 7/11); hold-out 7 pass, 0.57 at ≥0.85. Rule not met, so `BatchAcceptFrom` stays unset and batch accept is off for qwen. Misses are mostly urgency.
- Dropped `partneros_verify_w2` and `partneros_verify_w2b` on the demo server (5433).

## Next

- Schedules page and run log UI. Dependency recall is watched (median 0.815; flag below 0.80).
- Gap found while wiring (build item, no requirement change): the Host does not read the local `ai.json` yet, so a scan uses the committed catalog (fake models) unless an instance's `appsettings.<instance>.local.json` sets the `Ai` roles.
- Optional, from the ADR-0017 review: in the run log, split a source's own new signals from backlog picked up; consider a lower `Triage:MaxPerCall` default (200 at about 1 s each adds 3+ minutes to a run).
- After that: the schedules page and run log UI, cancel and retry, the retention job, and the red-team cases (per provider, ADR-0016).

## Changes

| Open CRs | none |
|---|---|
| Implemented | CR-009 relative rate target + second-call trial (052f017; keep-or-drop with the lead) · CR-008 needs_human from rules + per-model threshold (9cb0341; targets not met on holdout, see Blocked) · CR-007 F1 gate (c74cc85: enforced when both models are real) |
| Accepted, not built | CR-001 schedules and run log · CR-002 settings and roles · CR-003 instance guard ✔, seed and reset, UI banner · CR-004 Notion importer · CR-005 S4 |

Index: [docs/changes](docs/changes/README.md)

## Environment

- .NET SDK 10.0.404 on Windows ✔. Docker Engine in WSL Ubuntu 24.04 ✔. `dotnet-ef` is a local tool (`dotnet tool restore`).
- Postgres 17 + pgvector: demo at `127.0.0.1:5433` (week 1 and week 2 migrations applied), work at `127.0.0.1:5434` (untouched). Passwords are in `.env`, which is git-ignored.
- Node 26.15.0 LTS via fnm (user install). `ant` CLI 2.20.0 in `%USERPROFILE%\.ant-cli` (on the user PATH).
- Keep an Ubuntu terminal open (`wsl -d Ubuntu-24.04`). Otherwise WSL stops after about a minute and the databases stop with it.
- Remote: `origin` = `git@yanghub:dev-hyang/partner-os.git` (public; personal SSH alias, never the `github.com` host). CI: https://github.com/dev-hyang/partner-os/actions
