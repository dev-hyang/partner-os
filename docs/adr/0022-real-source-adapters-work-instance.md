# ADR-0022: Real-source adapters for the work instance

- Status: Proposed
- Date: 2026-12-24
- Deciders: Tech Lead
- Related: ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0011, ADR-0018; CR-012

## Context

The work-instance pilot needs real signals from all four kinds of source: email, chat, tracker and merge requests (CR-012). Today every source in the repository is a `FixtureSource`.

ADR-0004 planned an `McpSource` that reuses the MCP servers the old `/partner` command uses. That assumption does not hold for a standalone app:

- The Microsoft 365 and Atlassian connectors used by `/partner` are hosted by the Claude app and signed in there. A .NET process on the laptop cannot call them.
- GitLab's MCP server and the systems' own REST APIs can be called directly with a personal token.

ADR-0005 §3 also puts every real-source adapter outside the repository. Its reason is employer data and private configuration. A client for a vendor's public API contains neither, and keeping it out of the repository would leave it without CI.

## Decision

1. **Code and configuration are split.**
   - Adapters for vendors' public APIs (Jira Cloud REST, GitLab REST, Microsoft Graph) live in this repository. They are tested only against synthetic recorded payloads.
   - Hosts, project keys, mailbox and channel scopes, and credentials live only in the work instance's local configuration. This amends ADR-0005 §3.
   - The ADR-0005 §4 blocklist check keeps guarding the repository.
2. **One adapter per system, each behind `ISignalSource`.** Each is read-only and maps fields only (ADR-0004 §4, ADR-0006). Each is a separate source with its own cursor and its own on/off switch (CR-010).

| Source | API and auth | What it reads | Cursor |
|---|---|---|---|
| tracker | Jira Cloud REST v3. Personal API token, read only. | Issues where I am assignee, reporter or watcher, or that mention me, updated since the cursor; their comments | `updated` time plus issue key |
| mr | GitLab REST v4. Personal access token with `read_api` only. | My to-do items (mentions, review requests, assignments) and the MRs and notes they point to | to-do id |
| email | Microsoft Graph, delegated sign-in with the device-code flow. `Mail.Read` only. | Configured folders (default Inbox) since the cursor | Graph delta link |
| chat | Microsoft Graph, delegated. `Chat.Read`, plus `ChannelMessage.Read.All` only for configured channels. | 1:1 and group chats, and configured channels, since the cursor | delta link or last-modified time per chat |

3. **Credentials** are stored with Windows DPAPI (current user) under `%USERPROFILE%\.partner-os\work\secrets\`. They are never in the database, logs, audit, settings history or repository. Graph refresh tokens are kept the same way. The app refuses to start the work instance if a credential file is readable by other users.
4. **Every call is an L0 read through the Tool Gateway** (ADR-0003). The host and scope must be in the work instance's `ApprovedEndpoints`. Anything else is refused at start.
5. **The first scan of a new source** uses a short look-back (default 7 days) and a hard page limit, so a misconfigured scope cannot flood the queue.
6. **Fallback if the tenant blocks Graph consent.** Email and chat then use a `DropFolderSource`: it reads JSON files in the fixture shape from a local folder, which the `/partner` command (or a manual export) writes using the connectors it already has. Jira and GitLab do not depend on this.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Direct vendor APIs, code in the repository (chosen) | CI-tested; no dependency on the Claude app; least privilege per source | Graph sign-in may need tenant consent |
| `McpSource` through the Claude-hosted connectors | Reuses approved access | Not callable from a standalone app |
| Drop folder only, fed by `/partner` | No new credentials at all | Depends on a Claude session running; slower; two moving parts |
| Adapters in a private repository | Matches ADR-0005 §3 literally | No CI; the code holds no employer data anyway |

## Consequences

- Positive:
  - All four sources can be built and tested now with synthetic payloads.
  - Each source can be switched off on its own if it behaves oddly.
- Negative / accepted costs:
  - The lead creates and rotates four credentials.
  - Graph may need an app registration or admin consent. Until then, email and chat use the drop folder.
- Follow-ups:
  - Recorded synthetic payloads per API, with contract tests.
  - A `sources test` host command that signs in, reads one page and prints counts only.

## How we will know it was wrong

- The tenant blocks both Graph consent and the drop-folder export.
- An adapter needs to interpret content to decide what to fetch.
- Payload shapes drift faster than the recorded contracts catch.
