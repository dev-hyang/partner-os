# Migration plan: legacy `/partner` Notion Review Queue → Partner OS (work instance)

| | |
|---|---|
| Status | Draft v0.1 (2026-12-13) |
| Applies to | The **work** instance only (ADR-0011). Nothing here touches the demo instance or this repository's data. |
| Precondition | Employer approval for the work instance; S1 weeks 1–5 done (pipeline, queue, settings) |

This repository contains the plan and the generic importer code only. The legacy data, its identifiers and its workspace links stay in the employer's systems and the work instance.

## 1. What exists today (from the `/partner` command definition)

| Store | Content | Migrate? |
|---|---|---|
| Review Queue (Notion database) | One row per request: Request, ID (PQ-n), Status, Track, Source, Source ID, Source link, From, Requester type, Received, Type, Urgency, Confidence, Roles, Jira, Proposed action, Injection flag, Due, Suggested slot, ICS file, Digest date, Last run, Autonomy, Auto-ran, Feedback, Feedback note, Rule applied; the row body holds a quoted excerpt (≤ 300 chars), reasoning and drafts | **Yes**: the core of the migration |
| Daily Digests (Notion database) and Confluence digest pages | Derived summaries | **No**: keep as a read-only archive and link to it from Partner OS |
| Run history page | One line per run | **No**: archive only. Partner OS run logs start fresh (ADR-0009) |
| Local state file | Watermark, chat ids, sprint snapshot, feedback log, tuned rules | **Partly**: watermark → source cursors; feedback log → corrections; rules → Classification settings (reviewed by hand) |

## 2. Field mapping

| Legacy field | Partner OS | Notes |
|---|---|---|
| Request (title) | `Candidate.title` | |
| ID `PQ-n` | `Candidate.legacyRef` | Kept and searchable, so old links and conversations still resolve |
| Source / Source ID / Source link | `Signal.source`, `sourceId`, `url` | email ← mail, chat ← chat app, tracker ← issue tracker, mr ← code review. Calendar items become source `meeting`, read-only in S1 |
| From, Requester type | `Signal.author`, `requesterType` | |
| Received | `Signal.receivedAt` | |
| Row body excerpt | `Signal.body` (excerpt only) | Kept at the legacy ≤ 300 chars; no full threads are imported |
| Type | `Classification.type` | Values are mapped through a table in the dry-run report. An unmapped value sets `needs_human` |
| Urgency P1 / P2 / P3 | `critical` or `high` / `normal` / `low` | P1 becomes `critical` only when Type is incident; otherwise `high` |
| Track | `Classification.track` | Tracks become the taxonomy in Settings → Classification |
| Confidence | `Classification.confidence` | `model = legacy-partner`, `promptVersion = legacy` |
| Injection flag | `Classification.injectionScore = 1` plus the flag | The quoted text stays quoted |
| Jira | `Relation(kind = related)` | |
| Due, Suggested slot | `Candidate.dueAt`, `suggestedSlot` | ICS file paths are dropped |
| Status | `Candidate.state` | See §3 |
| Roles, Auto-ran, Proposed action, drafts | `LegacyNote` attached to the candidate | Read-only. **Not** executable in Partner OS; S2 defines its own approval flow |
| Autonomy (L0 Draft … L3 Ship) | `LegacyNote` | ⚠ Different meaning: legacy levels say how far an agent went, while Partner OS L0–L3 (ADR-0003) are the risk of an action. Do not map one onto the other |
| Feedback, Feedback note, Rule applied | `Correction` rows | Becomes the private evaluation set of the work instance (§6) |

## 3. Status mapping

| Legacy Status | Partner OS | Visible in the active queue? |
|---|---|---|
| New | `Open` | Yes |
| Needs decision | `Open` + `needsHuman` | Yes |
| Drafted, Approved, Ready to execute | `Accepted`, plus a legacy note saying "had drafts or approval in legacy" | Yes, in an "Accepted (legacy in-flight)" view |
| Done | `Accepted`, resolution `done-legacy` | No (history view) |
| Dismissed | `Dismissed`, reason from Feedback, or `legacy` | No (history view) |

## 4. Importer design

- **Command**: `partner-os import legacy-queue --from <export.jsonl> [--dry-run]`. It runs inside the work instance.
- **Export step**: a read-only pull of all queue rows through the Notion API (an integration with read access to that one database) or through the Notion MCP. The token is referenced from the work instance's secret store. The export file stays on the work host.
- **Idempotent**: the upsert key is `legacyRef`, falling back to `(source, sourceId)`. Re-running updates rows instead of duplicating them, which allows repeated incremental imports during the shadow period.
- **Dry-run report**: counts by status, type and track; unmapped values; rows with no source link; rows that would merge with an existing candidate; and an estimated size. Nothing is written in dry-run mode.
- **Audit**: one `AuditEvent` per import run (actor `user:<owner>`, `action = import.legacy`), with counts.

## 5. Cut-over plan

| Phase | Duration | What happens | Exit criteria |
|---|---|---|---|
| 0. Prepare | 1 day | Configure work-instance Settings to mirror `/partner` config: same sources and scopes, priority people, tracks, noise rules. Point source cursors at the legacy watermark | Settings saved; Test connection ok for every source |
| 1. Dry run | 1 hour | Export, then `--dry-run`; fix the mapping table | No unmapped Type, Status or Track left |
| 2. Load | 1 hour | Import for real | Row counts match the export; 20 rows spot-checked side by side |
| 3. Shadow | 1–2 weeks | `/partner -scheduled` keeps running and writing to Notion. Partner OS scans the same sources independently. Daily incremental import of new legacy rows. A daily comparison shows items both found, only legacy found, and only Partner OS found | Agreement on "is a request" ≥ 90%; every miss explained or fixed; no `failed` run left unacknowledged |
| 4. Cut over intake | 1 day | Set `/partner -schedule off`. Partner OS becomes the intake. Mark the legacy queue read-only with a banner row linking to Partner OS | One week of daily use without needing the legacy queue |
| 5. Interim for S2 work | until S2 ships | For accepted items that need drafting or implementation, use the existing commands directly with the ticket key (`/jira -apply`, `/cspec`, `/rca`). `/partner -run` and `-approve` are retired with the scheduler, so there are not two sources of truth | — |

**Rollback** at any phase means setting `/partner -schedule on`. The import is read-only against Notion, so the legacy queue is never changed by the migration; only phase 4 adds a banner row.

## 6. Private evaluation from real feedback

Legacy `Feedback` values (`Useful as-is`, `Not mine`, `Noise`, `Wrong track`, `Wrong priority`) and corrections made in Partner OS are the most valuable labels you have, because they come from your real decisions. They are used **only inside the work instance** as a private golden set with the same metrics as ADR-0007. They are never exported to this repository or to the demo. What you learn from them can be re-expressed as new invented cases in the public set.

## 7. Risks

| Risk | Mitigation |
|---|---|
| Two systems both writing during the shadow period confuse the lead | Partner OS in shadow only reads and classifies. The lead keeps acting in Notion until cut-over |
| Legacy rows lack fields (older schema) | The dry-run report lists them; defaults set `needs_human` |
| Employer policy on storing message excerpts in a new system | Same excerpt limit as today (≤ 300 chars); confirm with the employer before phase 2; retention set in Settings → General |
| Notion API rate limits during export | Page through the API with backoff; the volume is small (hundreds of rows) |
