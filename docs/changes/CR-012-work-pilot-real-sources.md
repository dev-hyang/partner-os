# CR-012: Work pilot with all four real sources

| | |
|---|---|
| Status | Accepted |
| Raised | 2026-12-24 by the requirements session, from the S1 week 5 Blocked rows |
| Decided | 2026-12-24, lead |
| Slice | S1 |

## Why

Everything in S1 is built except the work-instance pilot. It was blocked on three lead decisions and two gaps:

- **Gateway:** may the classifier gateway receive redacted company content (ADR-0018)?
- **Sources:** the repository has fixture sources only, so the pilot has nothing real to read.
- **Urgency:** accuracy is 0.44 on the golden set.
- **Model settings:** the app does not read the local `ai.json`; only the eval does.

## Change

1. **Gateway approved.** The lead approved, on 2026-12-24, sending redacted company content to the classifier gateway. The gateway is added to the work instance's own `ApprovedEndpoints`. Per ADR-0018 its name is recorded there, not in this repository.
2. **All four sources**, through the connector bridge of ADR-0022: Jira (tracker), GitLab (MR), Outlook mail (email) and Teams (chat).
   - The lead's `/partner-export` Claude Code skill writes one JSON file per item to a local inbox, and partner-os reads it with `DropFolderSource`. No new tokens or app registrations are needed.
   - Build order: `DropFolderSource` with the inbox schema and synthetic samples; then the export skill, built with the lead and run by hand once per source; then the scheduled run.
   - The pilot starts when the first source's files ingest cleanly. Direct adapters replace the bridge later, one source at a time, when a credential exists (ADR-0022 §7). This was the lead's choice on 2026-12-24: "Yes, bridge first".
   - Every source has its own switch, so any one can be turned off at once if its results look wrong.
3. **The app reads `%USERPROFILE%\.partner-os\ai.json`** with the same precedence as the eval. In the work instance, the start-up rules of ADR-0016 and ADR-0018 still apply.
4. **Urgency is advisory during the pilot.** CR-013 defines how urgency is improved from real samples. Until then the queue shows urgency with "advisory", and a sort by recency is offered.
5. **Pilot procedure:**
   - Run the backup script before the first real scan.
   - First scan with a 7-day look-back.
   - The lead reviews the queue for one to two weeks and uses Correct for wrong type, urgency or duplicate judgments.

## Impact

| Area | Impact |
|---|---|
| PRD sections | none; §5.1 already lists the four sources |
| ADRs | ADR-0022 (Accepted 2026-12-24, bridge first); narrows ADR-0004 §2 for the work instance |
| Code | `DropFolderSource`, the inbox JSON schema and samples, a "no new files" warning, `ai.json` loading in the host; outside the repo: the export skill and its read-only settings |
| Schedule | about 2 days for the bridge; then the pilot |
| Lead actions | try the export skill by hand once per source; register the Windows Task Scheduler entry; no tokens or app registrations for the pilot |

## Decision

Accepted by the lead on 2026-12-24:

- **Gateway:** "Yes".
- **Sources:** "do all the source so that we can adjust if something weird happen (it's internal use and local db, all things are under control".
- **Urgency:** gather real samples first (CR-013).

## Implementation

Build session S1, in the order of Change §2, then set this CR to Implemented with the commits.

**Built 2026-12-24** (no dependency on ADR-0022):

- §1: the endpoint is in the work instance's git-ignored `appsettings.work.local.json`.
- §3: the host reads `ai.json` over `appsettings.json` and under the instance's own file, environment variables and the command line. `PARTNEROS_AI_SETTINGS` names another file, or `none` for the committed settings only (the tests use `none`).
- §4: the queue and the candidate page label urgency "advisory". The queue offers "Sort by: Newest message", which orders by when the newest member message was received. "Last updated" would not work here, because a first scan updates every Candidate at once. Urgency stays the default order.

**Bridge, repository part, built 2026-12-24:**

- §2: the inbox schemas and samples, `DropFolderSource`, the inbox permission check at start-up and the missed-export warning. The format and settings are in [docs/inbox](../inbox/README.md).
- Still to do with the lead: the export skill, its read-only run settings and one manual run per source.
