# ADR-0022: Real sources for the work instance through a connector bridge

- Status: Accepted
- Date: 2026-12-24
- Deciders: Tech Lead
- Related: ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0011, ADR-0018; CR-012

## Context

The work-instance pilot needs real signals from all four kinds of source: email, chat, tracker and merge requests (CR-012). Today every source in the repository is a `FixtureSource`.

ADR-0004 planned an `McpSource` that reuses the MCP servers the old `/partner` command uses. That only partly holds for a standalone app:

- **Outlook, Teams and Jira:** the connectors `/partner` uses are hosted by the Claude app and signed in there. A .NET process on the laptop cannot call them.
- **GitLab:** reached through a company-hosted MCP server that a .NET MCP client could call directly.
- **Direct vendor APIs:** they need credentials the lead does not have today: a Jira API token, and a Microsoft Entra app registration for Graph. The Entra registration usually needs IT approval.

The connectors already work inside Claude Code, under the lead's company account, and `/partner` already reads all four systems that way.

## Decision

1. **Bridge first.** A Claude Code skill, `/partner-export`, reads the four systems through the connectors the lead already has. It writes **one JSON file per item** in the fixture shape to a local inbox folder (default `%USERPROFILE%\.partner-os\work\inbox\<source>\`). partner-os reads that folder with a `DropFolderSource`, one per source kind. Each has its own cursor and its own on/off switch (CR-010).
2. **The export copies; it does not interpret.**
   - Fields are copied as the connector returns them: id, version or updated time, author, received time, subject or title, body, thread or issue key, and a link.
   - There are no summaries, no rewording and no urgency guesses (ADR-0004 §4, ADR-0006).
   - Its cursor (last item time or id per source) lives next to the inbox. A rerun is idempotent: same id and version, same file name.
3. **The export runs read-only.**
   - The scheduled run is `claude -p "/partner-export"`. It allows only the connectors' read tools and writes inside the inbox folder.
   - Every send, post, comment, create, update or transition tool is denied in that run's settings, not only by the prompt. This matters because the content it reads is untrusted and could carry an instruction (ADR-0006).
4. **Where the parts live.**
   - The skill, its scopes and its schedule live in the lead's own Claude configuration, outside this repository (ADR-0005 §3).
   - This repository holds `DropFolderSource`, the JSON schema of an inbox file, and synthetic sample files with contract tests. Neither part contains employer data.
5. **The inbox on disk.**
   - The folder is readable by the current user only, and the work instance refuses to start otherwise.
   - After a file is ingested it is deleted. With `Sources:Bridge:KeepIngestedDays` set, it is moved to `processed\` for that many days instead.
   - A file that fails the schema is moved to `rejected\` with a reason. It is counted in the run log and never half-ingested.
6. **First scan.** The export's first run per source looks back 7 days with a hard item limit, so a wrong scope cannot flood the queue.
7. **Direct adapters later, one source at a time,** when the credential exists. A source can move from the bridge to a direct adapter without changes elsewhere, because both implement `ISignalSource`.
   - **GitLab:** an `McpSource` on the company GitLab MCP server.
   - **Jira:** REST with a personal API token.
   - **Outlook and Teams:** Graph, only if IT approves an app registration.
   - **Credentials:** a direct adapter keeps its credential encrypted with Windows DPAPI under `%USERPROFILE%\.partner-os\work\secrets\`, and its host must be in `ApprovedEndpoints`.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Connector bridge first (chosen) | No new credentials or IT approval; reuses access the lead already uses; about 2 days to build | Up to one schedule interval of delay; needs the laptop on and Claude Code signed in; content is read by the company's Claude on the way, as `/partner` already does |
| Direct vendor APIs now | Lower delay; no second moving part | Blocked on a Jira token and an Entra app registration |
| `McpSource` for every source | Matches ADR-0004 | Only GitLab's server is callable from the app |

## Consequences

- Positive:
  - The pilot can start as soon as the skill and `DropFolderSource` exist.
  - All four sources arrive at once, and each can be switched off on its own.
- Negative / accepted costs:
  - Two moving parts: the schedule and the app.
  - If the export stops, the run log shows the source as "no new files". The queue banner warns after 2 missed intervals.
  - Raw company content sits briefly in a local folder before ingest.
- Follow-ups:
  - The JSON schema and synthetic samples per source, with contract tests.
  - The export skill and its read-only settings, built with the lead.
  - A Windows Task Scheduler entry, which the lead registers.

## How we will know it was wrong

- The export cannot be kept read-only by settings.
- The connectors cannot return the fields triage needs.
- The delay or the export's cost per run is too high for the pilot. Then move the busiest source to a direct adapter first.
