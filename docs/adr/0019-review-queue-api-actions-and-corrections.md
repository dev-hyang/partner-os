# ADR-0019: Review queue: REST API, Candidate actions, corrections and the web app

- Status: Accepted with conditions (2026-12-16, requirements session): see "Conditions of acceptance".
- Date: 2026-12-16
- Deciders: Tech Lead (requirements session accepts); proposed by the S1 build session
- Related: PRD S1 §5.3, §5.6, US-2, US-4, US-5, US-10; ADR-0002 (React + Vite + TypeScript), ADR-0006, ADR-0010, ADR-0013, ADR-0014, ADR-0017

## Context

- A scan now ends in Candidates with linked signals, classifications and relations (ADR-0017). Nothing shows them yet: the host has no API apart from `/health`, and there is no web app.
- PRD §5.3 asks for a queue (sorted by urgency, then recency; filters), a detail view, six actions (Accept, Merge into, Split, Dismiss with a reason, Snooze until a date, Correct) and a previewed batch accept. US-5: Accept, Dismiss and Snooze change state within 300 ms, and an audit event records who, what changed and the previous state. A correction becomes a labeled example for evaluation.
- §5.6 and ADR-0010: four roles; one server-side `IAuthorizer`; the UI reads `GET /me/capabilities` and shows forbidden controls disabled with a reason; a direct call without the role returns 403 and is audited. S1 demo mode has a single local account; the hosted work instance uses OIDC.
- Facts: `Candidate` already has the states Open, Accepted, Dismissed, Snoozed and Merged. `AuditEvent` has actor, action, target, level, decision and time, but no before or after state. Modules may not read each other's tables (ADR-0014).
- Assumption: the demo and the work pilot have one to a few reviewers, so conflicts are rare but possible (two tabs).

## Decision

**Each module maps its own versioned REST endpoints; Triage owns the review actions and corrections; audit goes through the outbox; the web app lives in `web/` and is served by the host.**

1. **API.** ASP.NET Core minimal APIs under `/api/v1`, mapped by each module (`MapTriageEndpoints`, `MapAccessEndpoints`) and composed in the host. JSON in camelCase; errors as `application/problem+json`. Endpoints for the queue: `GET /candidates` (filters `type`, `source`, `service`, `needsHuman`, `flagged`, `state`; keyset paging), `GET /candidates/{id}` (summary, every linked signal with its original text through Intake's `ISignalReader`, relations with score and reason, dependencies with evidence, confidence, cost), and one `POST` per action.
2. **Identity and authorization.** Cookie authentication (`HttpOnly`, `Secure`, `SameSite=Strict`) plus an antiforgery header on every unsafe method. Demo mode: one local account whose password hash comes from user secrets or `.env`, never the repository; work mode: OIDC (ADR-0010 §5), not built in S1. A new `PartnerOs.Access.Contracts` exposes `IAuthorizer.Can(user, workspace, capability)`; every endpoint calls it, and a denial returns 403 and writes an audit event with decision `denied`. `GET /api/v1/me/capabilities` returns the same capability set with a reason for each missing one ("Requires Member").
3. **Lifecycle.** Actions on a Candidate, each a method on the aggregate that checks its state:
   - **Accept** (Open or Snoozed → Accepted). In S1 an accepted Candidate *is* the `Triaged` work item; there is no second entity until S2.
   - **Dismiss** with a required reason (→ Dismissed). **Snooze** until a future date (→ Snoozed); the queue shows it as Open again once the date has passed, decided when read, with no job.
   - **Merge into** another open Candidate: the signals move to the target, the source becomes Merged with `MergedInto`, and the target takes the highest urgency.
   - **Split**: chosen signals leave for a new Open Candidate; at least one signal stays.
   - **Reopen** (Accepted, Dismissed or Snoozed → Open), so every action can be undone by a person rather than by editing data.
   - Optimistic concurrency on a row version: a stale action returns 409 and the UI reloads the item.
4. **Audit.** The action and an `AuditRequested` event are saved in one Triage transaction; the outbox (ADR-0013) delivers it to Audit. `AuditEvent` gains `Before` and `After` (jsonb, state and changed fields only, never signal text). The state change meets the 300 ms target; the audit row follows within the outbox's dispatch interval.
5. **Corrections as evaluation feedback.** Correcting the type, urgency, service or duplicate link updates the Candidate and stores a `triage.corrections` row: signal, field, model value, corrected value, who, when, model and prompt version. The eval gains `corrections export`, which writes these as labeled examples to a git-ignored local file under `data/`. Corrections never enter the committed golden set: that set stays synthetic (ADR-0005), and a work instance's corrections stay on that instance.
6. **Batch accept.** `POST /candidates/batch-accept/preview` returns the Candidates that qualify now: Open, not `needs_human`, not flagged for injection, confidence at or above a workspace setting (default 0.9). The preview returns their ids and versions, and `POST /candidates/batch-accept` accepts exactly those, re-checking each one. A Candidate that changed in between is skipped and reported, never accepted on stale data.
7. **Web app.** `web/` at the repository root: React + Vite + TypeScript, React Router, a small `fetch` wrapper, no UI kit. ESLint with `max-lines` 300 and `max-lines-per-function` 50 (project rule); Vitest and Testing Library for components. `npm run build` writes into the host's `wwwroot` (git-ignored), and in development Vite proxies `/api` to the host. CI adds Node LTS: `npm ci`, lint, typecheck, test and build.
8. **Untrusted text in the browser** (ADR-0006, US-4). Signal text is rendered as text only: never `dangerouslySetInnerHTML`, no Markdown or HTML rendering, links shown as text with `rel="noopener noreferrer"` when clickable, and inside a visibly quoted block. The host sends a strict Content-Security-Policy (`default-src 'self'`, no inline script).
9. **Accessibility and layout.** Keyboard operable (queue navigation, actions with visible focus), labelled controls, disabled controls with `aria-disabled` plus the reason as text, contrast at WCAG AA. Checked at about 390 px and 1280 px (§5.7 asks only for basic responsiveness).

## Conditions of acceptance (2026-12-16, requirements session)

These override the decision above where they differ.

1. **Corrections from the work instance are exported outside the repository** (amends §5). The demo instance may export to the git-ignored `data/` folder. The work instance exports to a folder outside the repository, by default `%USERPROFILE%\.partner-os\work\corrections\`. When `PARTNEROS_ENV=work`, the export refuses any path inside the repository folder. The repository is public, and a git-ignored file is one `git add -f` away from being pushed.
2. **Sign-in for the work pilot** (amends §2). The S1 work pilot uses the same single local account as the demo, and the host binds to `127.0.0.1` only. OIDC is built only when the work instance is shared with teammates, which needs its own ADR and employer approval (ADR-0011 §1).
3. **Model output is re-identified locally before the UI shows it** (ADR-0018 §7). Summaries, relation reasons and other model output are stored with tokens. The API replaces the tokens through the local re-identifier when it returns them to the signed-in user. `[SECRET]` is never restored. Original signal text comes from `ISignalReader` (raw, local) and needs no re-identification. Audit `Before` and `After` keep the tokenized form, never restored values.
4. **Batch accept is stricter** (amends §6).
   - The confidence threshold is per model, from the catalog and set from the eval like the CR-008 threshold, because self-reported confidence is poorly calibrated. **How it is set** (2026-12-17): among Candidates that pass every exclusion, the lowest threshold at which type, urgency and service are all correct with precision ≥ 0.95 on dev, confirmed on hold-out with the median of 3 runs. If fewer than 15 Candidates qualify, or no threshold reaches 0.95, the value stays unset and batch accept is off for that model.
   - Excluded as well: any `needs_human` reason, a second-opinion `disagreement`, an injection flag, and a Candidate with an unconfirmed duplicate or related candidate.
   - At most 20 Candidates per batch.
   - The preview step stays mandatory.

**Notes (no blocking change).**
- **Merge:** the source Candidate's relations move to the target; a relation that would point at the target itself is dropped.
- **Undo a merge:** Split on the target. Reopen does not cover Merged.
- **The PRD §4 "median tech-lead time per signal":** computed offline from audit timestamps (time from a Candidate first shown to its first action) in S1. No telemetry endpoint is needed yet.

## Implementation

- **Read side (2026-12-16).**
  - `GET /api/v1/candidates`: filters `state` (default open), `type`, `urgency`, `needsHuman`, `source`. Order: urgency (a stored `urgency_rank`), then most recently updated, then id. Keyset `cursor`; `limit` at most 100.
  - `GET /api/v1/candidates/{id}`: member signals (raw text from `ISignalReader`), their classifications, relations and dependencies, tokens and cost.
  - Summaries and relation evidence pass through the local `Reidentifier` (condition 3). `[SECRET]`, `[CODE: …]` and unknown tokens stay as they are.
- **Sign-in.**
  - `POST /api/v1/session`, rate-limited to 5 a minute; `DELETE /api/v1/session`; `GET /api/v1/antiforgery`; `GET /api/v1/me/capabilities`.
  - The cookie is `partneros.session` (HttpOnly, SameSite=Strict). Every call other than GET, HEAD and OPTIONS needs the `X-CSRF-TOKEN` header.
  - The password hash comes from `Auth:LocalAccount:PasswordHash`, set through user secrets or the environment. `PartnerOs.Host hash-password` reads a password from standard input and prints its hash.
  - The first sign-in makes the local account the workspace's Owner.
- **Access.** `PartnerOs.Access.Contracts` holds `IAuthorizer`, `Capabilities` and the `RequireCapability` endpoint filter. Viewers and up may read the queue.
- **Loopback.** The environment guard refuses any configured URL that is not loopback, demo and work alike (condition 2). `appsettings.json` sets `http://127.0.0.1:5080`.
- **Headers.** A strict CSP (no inline script or style, no other origin), `nosniff`, `DENY` framing and `no-referrer` on every response.
- **Web app.** `web/` (React 19, Vite, React Router, TypeScript 6.0 until typescript-eslint supports 7) builds into the host's `wwwroot`. CI runs `npm ci`, lint (`max-lines` 300, `max-lines-per-function` 50, no `dangerouslySetInnerHTML`), typecheck, tests and build.
- **Actions (2026-12-17).**
  - `POST /api/v1/candidates/{id}/accept | dismiss | snooze | reopen | merge | split`, Members and up (`queue.act`). Each body carries the `version` the reviewer saw.
  - The version is PostgreSQL `xmin` (no column). A version that differs on load, or a row changed between load and save, answers 409 `urn:partner-os:stale`. An action the state does not allow answers 409 `urn:partner-os:refused` with the reason. A missing dismiss reason, snooze date or split selection answers 400.
  - Dismiss stores its reason (`dismiss_reason`, at most 500 characters). Merge sets `merged_into`, leaves the source with no signals, and drops moved relations that would point at the target's own signals or repeat one it has. Split recomputes type and urgency on both sides from the stored classifications.
  - A snooze whose date has passed is listed and shown as open (decided when read).
- **Audit.**
  - `PartnerOs.Audit.Contracts` holds `AuditRequested`. Triage saves it with the action in one transaction, and the outbox delivers it to Audit, which writes the row under the event's id, so a second delivery changes nothing.
  - `audit_events` gains `before` and `after` (jsonb). They hold the state and the changed fields only, in stored (tokenized) form, never signal text. Merge writes one row for the source and one for the target; split writes one for each side.
- **Web.** The detail page has the action bar (Accept, Dismiss with a required reason, Snooze with a date, Merge into an open Candidate, Reopen) and a split panel. Without `queue.act` the buttons are disabled and the reason is shown as text. A 409 reloads the item and says so.
- Migrations `ReviewActions` (triage) and `AuditBeforeAfter` (audit).
- **Corrections (2026-12-17).**
  - `POST /api/v1/candidates/{id}/correct` with `version`, `signalId`, `field` (type, urgency or service) and `value`. Type and urgency replace the Candidate's own; a service correction lives on the row only. An unknown field or a value outside the type or urgency codes, or a service that is not a lower-case code, answers 400.
  - `triage.corrections` keeps signal key, source, field, model value, corrected value, who, when, model and prompt version. Merge and split are the person's verdict on duplicate links, so they add one `duplicate` row per moved signal (the key of the signal it is the same need as, or `none`). The detail view lists a signal's corrections.
  - The export is a host command, not an eval command: `PartnerOs.Host corrections export [--out file]` writes JSON lines of keys and codes (no text, no reviewer). It needs the instance's database and `PARTNEROS_ENV`, which the eval tool does not have. With `work` it refuses any path inside a repository (a folder above it holds `.git` or `PartnerOs.slnx`, links followed); the default is `%USERPROFILE%\.partner-os\work\corrections\`. A demo export inside the repository may only go to `data/`.
- **Batch accept (2026-12-17).**
  - `POST /api/v1/candidates/batch-accept/preview` scans up to 200 open Candidates in queue order and returns at most 20 that qualify, the reasons the others were left out, and a token: a time-limited (10 minutes) data-protection payload naming the user, the workspace and exactly those ids and versions.
  - `POST /api/v1/candidates/batch-accept` with the token and a subset of its items. Anything outside the token, a missing or expired token, another user or more than 20 answers 400. Each item is re-checked on fresh data; a changed one is skipped with its reason. Audit action `candidate.batch_accept`.
  - Excluded: not open; any `needs_human` reason or unclassified member; a second-opinion disagreement; any injection value other than `none`; a duplicate or related relation to another Candidate's signal; a model grouping of several signals that no merge confirmed; confidence below the model's `BatchAcceptFrom` in the catalog. A model without that value qualifies nothing. The demo's fake model has 0.9; real models need a value measured with the eval.
- **Refused calls (2026-12-17).** The capability filter records each 403 as an audit event through the Access outbox: action `access.denied`, decision `deny`, target the method and route pattern (never the path, so no ids or query values), and the capability and reason in `After`.
- **Stale sessions (2026-12-23).** Every `/api` call checks that the cookie's account is still configured and still a member. If not (a demo reset, a removed member), the server clears the cookie and answers 401, with no `access.denied` row because there is no session to audit. The web app then shows sign-in with "Your session ended. Sign in again." A member who lacks a role still gets 403.
- **Newest first (2026-12-24, CR-012 §4).** `GET /api/v1/candidates` takes `sort=urgency` (default) or `sort=newest`: the latest `received_at` of the member signals, then id. Rows from before migration `SignalReceivedAt` (triage) have no time and fall back to the Candidate's creation time. A cursor from one order answers 400 in the other.
- Migration `Corrections` (triage).

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Endpoints per module, actions in Triage (chosen) | Fits ADR-0014; one transaction per action; modules stay small | Host composes several endpoint groups |
| A separate Review module | Clear UI-facing boundary | Would need Triage's tables or copies of them (breaks ADR-0014), or chatty contracts |
| Audit write in the same request through Audit's DbContext | Audit row is immediate | Two DbContexts in one transaction, or a lost audit event on failure; ADR-0013 exists for this |
| Bearer tokens in browser storage | Simple for an API | Token readable by any injected script; cookies with `SameSite=Strict` plus antiforgery are safer for a same-origin SPA |
| Corrections appended to the golden set | One place for labels | Would put work data in a public repository; the golden set must stay synthetic |
| A UI kit (MUI, Ant) | Faster tables and dialogs | Heavy bundle, theming work; plain components keep the bundle small and the markup accessible by design |

## Consequences

- Positive: the queue reads and acts on Candidates without breaking module boundaries; every action is reversible and audited with its previous state; corrections feed the eval without leaking work data.
- Negative / accepted costs: audit rows appear after a short delay; a second toolchain (Node) in CI; the demo sign-in is a local password, adequate only for a single-user demo.
- Follow-ups: the §4 metric "median tech-lead time per signal" needs a small UI telemetry endpoint (a later slice); OIDC for the work instance; the run log and schedules pages (§5.4) reuse the same API and auth pattern.

## How we will know it was wrong

- Audit rows lag visibly (more than a few seconds) or go missing: move the audit write into the request.
- Two reviewers regularly hit 409s: add locks or presence.
- Corrections turn out to be needed in CI: then a synthetic correction set has to be curated, not exported.
