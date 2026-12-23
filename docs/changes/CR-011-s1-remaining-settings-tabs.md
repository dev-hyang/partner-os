# CR-011: What the Classification, Catalog, Notifications, Evaluation and Audit tabs do in S1

| | |
|---|---|
| Status | Implemented |
| Raised | 2026-12-23 by the S1 build session |
| Decided | 2026-12-23, requirements session (on the lead's CR-010 pattern) |
| Slice | S1 |

## Why

PRD §5.6 lists five more tabs for week 5. As with CR-010, most of their edits depend on something S1 does not have:

| Tab | What is missing in S1 |
|---|---|
| Classification | Type and urgency labels are fixed in the schema, the prompt and the golden set, so an edited label would not be measured by any eval. The `needs_human` threshold is chosen per model from the eval (CR-008); a value typed by hand would bypass that. A priority-people list and a dedupe window have no code behind them. |
| Catalog | The catalog is a file read at start, and it is part of the prompt. Editing it in the app needs validation, a new home in the database and a new eval run. |
| Notifications | One banner exists (failed or partial runs). There are no per-person preferences to store it in. |
| Evaluation | Pass lines and CI suites live in the repository on purpose: a pass line changed in the app would no longer guard the build. Reports are written on the developer's machine, not in the instance. |
| Audit | Nothing. The events exist and can be shown. §5.6 names what a Viewer and a Maintainer see, but not a Member. |

## Change

| Tab | In S1 | Minimum role to edit |
|---|---|---|
| Classification | Read-only: the labels, the `needs_human` threshold of the current model and the duplicate threshold | — (editing after S1) |
| Catalog | Read-only: services with contracts, upstream and downstream | — (editing after S1) |
| Notifications | Not a tab in S1. The run banner stays as it is | — |
| Evaluation | Not a tab in S1. Results are in the README and `eval/` | — |
| Audit | Built: time, actor, action, target and decision, newest first, with paging. A Viewer or a Member sees their own actions; a Maintainer or the Owner sees all | — (read-only by design) |

## Impact

| Area | Impact |
|---|---|
| PRD sections | S1 §5.6: extend the "S1 scope" note |
| ADRs | none |
| Code | Three read-only tabs. Audit needs a read endpoint in the Audit module |
| Schedule | inside week 5 |

## Decision

Accepted, with two additions to the Audit tab:

- **It shows the stored values only.** Before and after values are kept in tokenized form (ADR-0019); the tab never detokenizes them and never shows raw signal text. A redaction token appears as the token.
- **"Own actions" means rows whose actor is the signed-in account.** `system` rows (retention, scans) and `access.denied` rows are seen by Maintainer and Owner only.

The rest follows the pattern the lead chose for CR-010: each tab shows real state in S1, and nothing is editable before there is a safe way to apply the edit. Classification and Catalog stay read-only because an edit there changes what the classifier sees without an eval run; pass lines stay in the repository so they keep guarding the build.

## Implementation

Built in a4deea0. `GET /api/v1/audit` returns 50 rows a page, newest first. A new capability `audit.all` (Maintainer) decides whose rows are in it; without it the server returns only rows whose actor is the signed-in account, and never `access.denied`. Tests call the endpoint as Viewer, Member, Maintainer and Owner. Classification and Catalog read `/triage/setup` and `/triage/catalog`.
