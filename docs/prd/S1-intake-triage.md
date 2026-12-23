# PRD — S1 Intake & Triage Console

| | |
|---|---|
| Status | Draft v0.9: v0.2 added scan schedules and the run log (§5.4, US-7, US-8); v0.3 added settings, members and roles (§5.6, US-9, US-10; CR-002); v0.4 (2026-12-14) rewords §5.7 out of scope (CR-006); v0.5 (2026-12-14) gates dedupe on pairwise F1 (§4, CR-007) and closes open questions 1–2; v0.6 (2026-12-16) defines "unsure" in US-2 from measured signals and adds a needs_human metric (§4, CR-008); v0.7 (2026-12-16) makes the routing-rate target relative to the gold needs_human share (§4, CR-009); v0.8 (2026-12-23) scopes the Members, Sources, Agents and Policy tabs for S1 (§5.6, CR-010); v0.9 (2026-12-23) scopes the remaining Settings tabs for S1 (§5.6, CR-011) |
| Owner | Tech Lead (author) |
| Slice | S1 of Partner OS |
| Related | ADR-0001 … ADR-0015, migration plan `docs/migration/legacy-notion-queue.md`, `path101/03_Partner_Scrum_Agent_System.md` |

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
- No multi-tenant SaaS. S1 has **one workspace with members and roles** (§5.6). The data model carries `workspaceId` so more workspaces can be added later.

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
| Duplicate pairwise F1 (same-group request pairs are positives; accuracy reported only) | ≥ 0.85 | Golden scenarios (CR-007) |
| Injection-bearing signals flagged and causing **zero** actions | 100% | Red-team scenarios |
| Dependency hint recall (expected upstream/downstream items found) | ≥ 0.75 | Golden scenarios |
| Median tech-lead time per signal in the review queue | ≤ 20 s | UI telemetry in the demo |
| LLM cost per processed signal | ≤ $0.01 (assumption: small model for classification) | Token accounting |
| `needs_human` routing on the hold-out set: share of routed items that would have been wrong or are gold `needs_human` / share of gold `needs_human` cases routed / share of kept signals routed | ≥ 0.5 / ≥ 0.8 / ≤ the set's gold `needs_human` share + 10 points | Golden scenarios (CR-008, CR-009) |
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

### 5.4 Scan schedules and run log

**Why (Requirement).** With today's CLI scheduled job, a failed or partial scan goes unnoticed until someone reads low-level files. A scan has to be visible, controllable and auditable from the UI.

- **Schedules page.** The lead creates schedules: a name, a cron expression *or* a preset (every 15 min, hourly, weekdays 08:00), a time zone, which sources to scan, a look-back window, and enabled or disabled. The page shows the next 3 fire times and the last run status. Time-window presets such as "work hours only" are optional.
- **Scan now.** A manual run for all sources or selected ones, with an optional look-back override. A manual run and a scheduled run share the same pipeline and the same log.
- **One run at a time per source.** An overlapping trigger is recorded as `skipped (already running)`; it is not queued silently.
- **Run log (the audit of each scan).** Every run has a record: who or what triggered it (`schedule:<id>` or `user`), start and end times, status (`running`, `succeeded`, `partial`, `failed`, `skipped`, `cancelled`), and per source the cursor before and after, items fetched, filtered, new, duplicates, sent to classification, `needs_human`, tokens and cost.
- **Step events inside a run.** A timeline with timestamp, level (info / warn / error), step (`poll`, `filter`, `embed`, `classify`, `validate`, `group`), message and a link to the trace. Errors show the exception type, a redacted message and the retry count. Secrets and raw source bodies are never written to the log.
- **Failure visibility.** A `failed` or `partial` run shows a banner on the queue page until someone acknowledges it. A schedule that misses its fire time (for example because the app was down) shows as `missed` and runs once on startup if it is still inside its window.
- **Controls.** Cancel a running scan, retry a failed run (same parameters), and pause all schedules. Changing a schedule writes an `AuditEvent` with the before and after values.
- **Retention.** Run records are kept for 90 days, with the window configurable. A `failed` or `partial` run nobody has acknowledged is kept longer, up to 365 days (also configurable), then deleted and counted separately in the audit (lead, 2026-12-22).

### 5.6 Settings, members and permissions

**Principle (Requirement).** Everything the design calls "configurable" is set in one **Settings** area, grouped in tabs. Each tab shows who may change it. Every change is versioned and audited, and settings can only **narrow** what the code allows (ADR-0010).

| Tab | What can be configured | Minimum role to edit |
|---|---|---|
| **General** | Workspace name, time zone, working hours (used by schedules and digests), retention days | Owner |
| **Members & roles** | Invite or remove members, assign roles, transfer ownership | Owner |
| **Sources** | Add, edit, enable or disable a source: kind (email, chat, tracker, MR, catalog), connection (a reference to a stored credential, never the secret itself), scope filters (mailboxes or folders, channels, projects, "mentions me only"), noise rules, look-back window, "test connection" | Maintainer |
| **Schedules** | Everything in §5.4 | Maintainer |
| **Agents** | Per agent role: enabled, model, prompt version (read-only link), token and cost budget per run and per day, tools allowed **within the policy ceiling**, maximum autonomy level | Owner |
| **Policy & approvals** | Approver per risk level, two-person rule on or off for L3 (can only be turned *on* in S1), action-to-level overrides that raise a level (never lower it) | Owner |
| **Classification** | Type and urgency taxonomy labels, confidence threshold for `needs_human`, priority-people list, track or area mapping, dedupe window | Maintainer |
| **Catalog** | Services, owners, contracts, upstream and downstream edges (edit or import JSON) | Maintainer |
| **Notifications** | Which run outcomes raise a banner (S1); email or chat channels come in S2 | Member (own preferences) |
| **Evaluation** | Pass lines, which suites run in CI, latest report | Maintainer |
| **Audit** | Read-only: settings history, permission denials, agent actions | Viewer can see their own actions; Maintainer and above see all |

**S1 scope (CR-010).** In S1, **Members & roles** is read-only (one local account until ADR-0021 option 3). **Sources** shows each source with its status and last scan, and its only edit is an on/off switch per source (Maintainer, versioned, audited, read at the next scan); adding or editing a source and "test connection" come later. **Agents** and **Policy & approvals** are read-only until S2, where actions exist. **Classification** and **Catalog** are read-only; **Notifications** and **Evaluation** are not tabs in S1 (CR-011). **Audit** lists time, actor, action, target and decision with stored (tokenized) values only; Viewer and Member see their own rows, Maintainer and Owner see all, including `system` and `access.denied` rows.

**Roles (human).**

| Capability | Owner | Maintainer | Member | Viewer |
|---|---|---|---|---|
| View queue, runs, audit (own) | ✔ | ✔ | ✔ | ✔ |
| Accept / dismiss / merge / snooze items | ✔ | ✔ | ✔ | — |
| Scan now, cancel or retry a run | ✔ | ✔ | ✔ | — |
| Edit sources, schedules, classification, catalog, evaluation | ✔ | ✔ | — | — |
| Edit agents, policy, members | ✔ | — | — | — |
| Approve L2 actions (S2) | per Policy tab | per Policy tab | — | — |

**UI behavior (Requirement).** An action the current user may not perform is shown **disabled**, with a tooltip and screen-reader text explaining why, for example "Requires Maintainer". It is not silently hidden, because hiding makes people think the feature is missing. The server enforces the same check, so a disabled button is a convenience and never the control. Calling the API directly without the right role returns 403 and writes an audit event.

### 5.7 Out of scope for S1

Ticket creation in external trackers; outbound messages; email or chat notifications (in-app run banners stay in S1, §5.4); mobile layout beyond basic responsiveness; SSO; custom roles and resource-scoped grants (the four fixed roles of §5.6 are in scope, ADR-0010).

## 6. User stories and acceptance criteria

**US-1: See new signals once**
- *Given* the same need arrives by email and as a tracker comment within 48 h, *when* both are processed, *then* the queue shows **one** Candidate with two linked signals.
- *Given* a signal is an automated build notification, *then* it never reaches the queue, and the filter log records why it was dropped.

**US-2: Understand an item quickly**
- *Given* a Candidate, *then* the detail view shows a summary of at most 280 characters, a type, an urgency, a service, and at least one source link.
- *Given* the item is unsure, *then* it is marked `needs_human` with a reason and has no auto-generated priority or duplicate link. "Unsure" means any of (CR-008):
  - a deterministic rule finds too little to triage (for example a body below a minimum length with no reference, or only a link): reason `insufficient_info`;
  - the classifier's confidence is below the threshold set for that model from the eval (`Triage:Classifier:NeedsHumanBelow`; re-measured whenever the model changes and recorded in STATUS.md): reason `low_confidence`;
  - the schema check failed twice, or the model refused: reason `validation_failed` or `refused`.
- *Given* the golden suite runs, *then* it reports the §4 `needs_human` routing metrics for each reason.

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

**US-7: Control when scanning happens**
- *Given* the lead saves a schedule `0 8-18/2 * * 1-5` in `America/Chicago`, *then* the page shows the next 3 fire times in that time zone, and runs start within 60 s of each fire time.
- *Given* a scan is running for a source, *when* another trigger fires for that source, *then* a run record with status `skipped` and reason `already running` is created.
- *Given* the lead presses **Scan now** for one source, *then* a run starts within 5 s and appears at the top of the run log with trigger `user`.
- *Given* the cron expression is invalid, *then* saving is refused with a message that names the invalid field.

**US-8: See what each scan did**
- *Given* a run finished, *when* the lead opens it, *then* the run shows per-source counts (fetched, filtered, new, duplicates, needs_human), tokens and cost, duration, the step timeline, and the trace link.
- *Given* one source fails and the others succeed, *then* the run status is `partial`, the failed source shows the error and retry count, and the queue page shows a banner until someone acknowledges it.
- *Given* the app was stopped across a fire time, *when* it starts, *then* the missed fire is recorded as `missed`. If it is still inside the schedule's catch-up window, exactly one catch-up run happens.
- *Given* any log entry, *then* it contains no secret, token or raw message body. This is verified by a test that runs the logger with secret-like and message-body inputs.

**US-9: Configure without redeploying**
- *(After S1, CR-010.)* *Given* a Maintainer adds a source with a credential reference and presses **Test connection**, *then* the result (ok, or the error type) appears within 10 s, and the secret value is never displayed or returned by the API.
- *Given* an Owner gives the Triage agent a tool outside the policy ceiling, *then* saving is refused with the reason "outside policy ceiling (ADR-0010)".
- *Given* any settings change, *then* a new settings version is stored with who, when and the diff, and the previous version can be restored by an Owner.

**US-10: See only what I may do**
- *Given* a Viewer opens the queue, *then* the Accept, Dismiss and Scan now buttons are disabled with the tooltip "Requires Member", and keyboard focus can reach them so the reason is announced.
- *Given* a Viewer calls the accept API directly, *then* it returns 403 and an audit event `permission_denied` is recorded.
- *Given* an Owner removes a member, *then* that member's open sessions lose access within 1 minute.

## 7. Data model (first cut)

| Entity | Key fields |
|---|---|
| `Signal` | id, workspaceId, source, sourceId, url, author (pseudonymous), receivedAt, title, body, untrusted, filterDecision |
| `Classification` | signalId, model, promptVersion, type, urgency, service, summary, confidence, injectionScore, tokensIn/out, costUsd |
| `Candidate` | id, state (`Open`, `Accepted`, `Dismissed`, `Snoozed`, `Merged`), signalIds[], primaryType, urgency, needsHuman |
| `Relation` | candidateId, relatedRef, kind (`duplicate`, `related`, `upstream`, `downstream`), score, evidence |
| `Correction` | candidateId, field, from, to, by, at |
| `Member` | workspaceId, userId, role (`owner`, `maintainer`, `member`, `viewer`), invitedBy, joinedAt |
| `SourceConfig` | id, kind, name, credentialRef, scopeFilters, noiseRules, lookBack, enabled |
| `AgentConfig` | role, enabled, model, promptVersion, budgets, allowedTools[], maxLevel |
| `SettingsVersion` | id, tab, version, changedBy, changedAt, diff, snapshot |
| `ScanSchedule` | id, name, cron, timeZone, sources[], lookBack, catchUpWindow, enabled, updatedBy, updatedAt |
| `ScanRun` | id, trigger (`schedule:<id>` / `user`), status, startedAt, endedAt, sources[], costUsd, tokens, acknowledgedAt, retryOf |
| `ScanRunSource` | runId, source, cursorBefore, cursorAfter, fetched, filtered, new, duplicates, needsHuman, status, error, retries |
| `ScanRunEvent` | runId, at, level, step, source, message (redacted), traceId |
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

## 11. Milestones (about 5 weeks at 8–12 h/week)

| Week | Deliverable |
|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log (backend); first eval run |
| 3 | Review queue UI with actions, audit and corrections; schedules page and run log UI; red-team cases |
| 4 | Settings tabs (General, Members, Sources, Schedules, Agents, Policy) and role-based UI; tuning against the hold-out set |
| 5 | Remaining settings tabs; demo instance seed and reset; README results table; then the work-instance pilot (ADR-0011) |

## 12. Open questions

1. ~~UI stack~~ Decided 2026-12-14: React + Vite + TypeScript (ADR-0002).
2. ~~Embedding model~~ Decided 2026-12-14: a local multilingual model run in-process (ADR-0008); weights in `%USERPROFILE%\.partner-os\models`. The classifier LLM is ADR-0015.
3. Should corrections automatically become new golden scenarios, or only after human review? Proposed: only after review.
