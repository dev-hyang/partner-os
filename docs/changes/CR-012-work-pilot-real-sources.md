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
2. **All four sources**, built as ADR-0022 describes: Jira (tracker), GitLab (MR), Outlook mail (email) and Teams (chat).
   - Build order: Jira and GitLab first (personal tokens), then Outlook, then Teams (Graph sign-in).
   - The pilot starts as soon as the first source works. Each later source is switched on when ready.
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
| ADRs | ADR-0022 (new, Proposed); amends ADR-0005 §3 and ADR-0004 §2 once accepted |
| Code | four adapters, a credential store, `sources test`, `ai.json` loading in the host |
| Schedule | about 1 to 1.5 weeks: Jira and GitLab about 2 days, Outlook and Teams about 3 days, plus Graph consent |
| Lead actions | create a Jira API token and a GitLab token (`read_api`); sign in to Graph once with the device code; check whether the tenant allows `Mail.Read` and `Chat.Read` consent |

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
