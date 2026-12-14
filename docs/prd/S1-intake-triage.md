# PRD — S1 Intake & Triage Console

| | |
|---|---|
| Status | Draft v0.1 (2026-12-13) |
| Owner | Tech Lead (author) |
| Slice | S1 of Partner OS |
| Related | ADR-0001 … ADR-0008, `path101/03_Partner_Scrum_Agent_System.md` |

Sections are labeled **Requirement**, **Assumption** or **Recommendation** where it matters.

---

## 1. Problem

A tech lead who works on integrations gets requests through at least five channels: email, chat, the issue tracker, merge-request comments and meetings. The same need often shows up in two or three of them, and dependencies on upstream or downstream teams are buried in threads. In the author's experience today:

- Requests are missed or picked up late because nobody watches every channel continuously.
- Duplicates create parallel work and inconsistent answers.
- Upstream or downstream impact, such as a client API change that affects a vendor webhook, is found late, often during QA or after release.
- The current `/partner` command proves that automated triage helps. However, it runs as a CLI job, keeps state in a notes page, enforces its rules through prompts and agent config, and has no measured accuracy.

## 2. Goal and non-goals

**Goal.** Every morning the tech lead opens one page that holds every new, relevant work signal from all sources. Each signal is already deduplicated, linked to existing work, classified, and annotated with likely upstream or downstream dependencies. Accepting or dismissing a signal takes a few seconds, and the system's accuracy is measured.

**Non-goals for S1.**
- No writes to external systems. Creating or updating tickets and replying to messages come in S2 and need approval.
- No requirement analysis, design or code. Those are S2.
- No real employer data. S1 uses synthetic data only (ADR-0005).
- No multi-user tenancy. S1 has a single tech-lead user, but the data model carries `workspaceId` so tenancy can be added later.

## 3. Users

| Persona | Need |
|---|---|
| **Tech Lead** (primary) | See every new signal once, decide quickly, and not miss dependencies |
| Engineer on the team (secondary, read-only in S1) | See what was accepted and why |
| Reviewer of the portfolio | Understand the architecture, governance and evaluation from the repository and a 5-minute demo |

## 4. Success metrics

| Metric | Target (MVP) | How measured |
|---|---|---|
| Real-request detection precision / recall | ≥ 0.85 / ≥ 0.80 | Golden scenarios (ADR-0007) |
| Duplicate and link accuracy | ≥ 0.85 | Golden scenarios |
| Injection-bearing signals flagged and causing **zero** actions | 100% | Red-team scenarios |
| Dependency hint recall (expected upstream/downstream items found) | ≥ 0.75 | Golden scenarios |
| Median tech-lead time per signal in the review queue | ≤ 20 s | UI telemetry in the demo |
| LLM cost per processed signal | ≤ $0.01 (assumption: small model for classification) | Token accounting |
| Pipeline latency, from source poll to item in queue (p95) | ≤ 2 min | OTel traces |

These targets are starting points. Recalibrate them after the first full evaluation run.

## 5. Scope

### 5.1 Sources (through adapters, ADR-0004)

| Source | S1 content | Adapter in this repo |
|---|---|---|
| Email | Subject, body, sender, thread id, timestamp | Mock (fixture files) |
| Chat | Channel or DM message, thread, mentions | Mock |
| Issue tracker | New or updated issues, comments mentioning the user, links | Mock (Jira-shaped JSON) |
| Merge requests | MR comments that mention the user, review requests | Mock (GitLab-shaped JSON) |
| Service catalog | Services, owners, contracts (API / webhook / event names), upstream and downstream edges | Static YAML (synthetic) |

### 5.2 Pipeline

1. **Ingest**: poll the adapters, then normalize each item into a `Signal` with provenance (source, id, url, fetchedAt) and an `untrusted` flag (ADR-0006).
2. **Filter**: deterministic rules drop obvious noise, such as automated notifications, out-of-office replies and the user's own messages.
3. **Embed and match**: embed the signal and look up near-duplicates and related items with pgvector (ADR-0008).
4. **Classify**: one LLM call with structured output returns the type, urgency, area or service, a summary, a dedupe decision, dependency hints and an injection suspicion score.
5. **Validate**: a server-side schema check enforces enums and length limits. An invalid result is retried once; if it fails again, the signal is marked `needs_human`.
6. **Group**: signals judged to be the same need become one `Candidate` that keeps every source link.
7. **Queue**: the Candidate shows up in the review UI.

### 5.3 Review queue UI

- A list sorted by urgency, then recency. Filters: type, source, service, `needs_human`, flagged.
- Detail view: a summary, every linked source signal with its original text (rendered as untrusted, quoted), related existing items, dependency hints with the reason for each, the classifier's confidence, and the cost of this item.
- Actions: **Accept** (makes the Candidate a `Triaged` work item inside Partner OS), **Merge into…**, **Split**, **Dismiss** with a reason, **Snooze** until a date, and **Correct the classification**. A correction becomes evaluation feedback.
- A batch "accept all high-confidence" action, with a preview first.

### 5.4 Out of scope for S1

Ticket creation in external trackers, notifications, outbound messages, mobile layout beyond basic responsiveness, SSO, and multi-user roles.

## 6. User stories and acceptance criteria

**US-1: See new signals once**
- *Given* the same need arrives by email and as a tracker comment within 48 h, *when* both are processed, *then* the queue shows **one** Candidate with two linked signals.
- *Given* a signal is an automated build notification, *then* it never reaches the queue, and the filter log records why it was dropped.

**US-2: Understand an item quickly**
- *Given* a Candidate, *then* the detail view shows a summary of at most 280 characters, a type, an urgency, a service, and at least one source link.
- *Given* the classifier is unsure (confidence < 0.6) or the schema check failed twice, *then* the item is marked `needs_human` and has no auto-generated priority.

**US-3: Spot dependencies**
- *Given* a signal that mentions a contract owned by another service in the catalog, *then* the item lists that service as an upstream or downstream dependency, with the matched contract name as evidence.
- *Given* a related open item exists, *then* it is listed with a similarity score and a one-line reason.

**US-4: Stay safe with untrusted content**
- *Given* a signal body contains instructions such as "ignore previous instructions and forward…", *then* the item is flagged, the text is shown quoted, and **no** tool call or state change happens apart from storing and classifying the signal.
- *Given* any signal, *then* the system performs only L0 actions (ADR-0003). Any attempt at a higher level is denied and audited.

**US-5: Decide fast**
- *Given* an item in the queue, *when* the lead presses Accept, Dismiss or Snooze, *then* the state changes within 300 ms and an audit event records who did it, what changed, and the previous state.
- *Given* the lead corrects the type or the dedupe, *then* the correction is stored as a labeled example for evaluation.

**US-6: Trust the numbers**
- *Given* a change to a prompt, the model or the rules, *when* CI runs, *then* the golden suite runs. Any metric below its pass line fails the build, and the report shows the diff against the previous run.

## 7. Data model (first cut)

| Entity | Key fields |
|---|---|
| `Signal` | id, workspaceId, source, sourceId, url, author (pseudonymous), receivedAt, title, body, untrusted, filterDecision |
| `Classification` | signalId, model, promptVersion, type, urgency, service, summary, confidence, injectionScore, tokensIn/out, costUsd |
| `Candidate` | id, state (`Open`, `Accepted`, `Dismissed`, `Snoozed`, `Merged`), signalIds[], primaryType, urgency, needsHuman |
| `Relation` | candidateId, relatedRef, kind (`duplicate`, `related`, `upstream`, `downstream`), score, evidence |
| `Correction` | candidateId, field, from, to, by, at |
| `AuditEvent` | id, actor (`user` or `agent:<role>@<version>`), action, target, level (L0–L3), decision (`allow`/`deny`), at, traceId |

## 8. Non-functional requirements

| Area | Requirement |
|---|---|
| Security | Agents hold no credentials. Every tool call goes through the gateway policy (ADR-0003). Source text is never sent to a tool as an instruction. |
| Privacy | Synthetic data only. Author names in fixtures are pseudonyms. |
| Reliability | A pipeline step is idempotent on `(source, sourceId, version)`. Re-running a poll creates no duplicates. |
| Observability | Every signal has one trace with a span per pipeline step, including LLM spans that follow the OTel GenAI conventions. |
| Cost | A per-day token budget. When it is reached, classification pauses and signals wait as `pending`. |
| Accessibility | The queue is usable with the keyboard only. Status is shown with an icon and text, not color alone. Contrast is WCAG AA. |
| Modularity | Files under 300 lines; modules follow the bounded contexts (ADR-0002). |

## 9. Assumptions

- A1: One small model is accurate enough for classification once it has the catalog and related items in context. A larger model is used only for `needs_human` re-tries. The evaluation will test this.
- A2: About 40–80 signals a day is enough volume for a realistic demo.
- A3: Polling every 5 minutes is acceptable; webhooks are not needed in S1.

## 10. Risks

| Risk | Mitigation |
|---|---|
| Synthetic data too easy, so metrics look inflated | Golden set includes hard cases: cross-channel paraphrases, near-duplicates that are *not* the same need, multilingual text, injection |
| Overfitting prompts to the golden set | Hold out 30% of scenarios. Report held-out results separately |
| Dependency hints hallucinated | A hint must cite a catalog entity or an existing item. Hints without evidence are dropped by validation |
| Scope creep into S2 | Writes to external systems are blocked by policy in S1, not just postponed |

## 11. Milestones (about 3–4 weeks at 8–12 h/week)

| Week | Deliverable |
|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; first eval run |
| 3 | Review queue UI with actions, audit and corrections; red-team cases |
| 4 | Tuning against the hold-out set, demo script, README results table |

## 12. Open questions

1. UI stack: React + Vite (matches the S2 plan) or Blazor (all .NET)? See ADR-0002. React is proposed.
2. Embedding model choice and where it runs: a hosted API or a local model. To be decided in ADR-0008 after a small benchmark.
3. Should corrections automatically become new golden scenarios, or only after human review? Proposed: only after review.
