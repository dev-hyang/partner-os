# partner-os · project rules

Adds to `sideworks/CLAUDE.md`; it does not replace it.

## Design first
- Every decision that is costly to reverse gets an ADR in `docs/adr/` (template `0000-template.md`) **before** the code that depends on it. Status flow: Proposed → Accepted → (Superseded by ADR-NNNN).
- A feature starts from the PRD's acceptance criteria. Tests come from the AC, not from the implementation.

## Sessions, changes and status
- **Requirements session vs build sessions.** PRDs, ADR decisions, change requests and slice order are decided in the requirements session. A build session (for example "S1 Build") implements what the PRD and accepted CRs say.
- **No silent requirement changes.** A build session never edits a PRD's requirements. If the PRD is wrong, unclear or incomplete, write `docs/changes/CR-NNN-*.md` with Status `Proposed` (template `0000-template.md`), list it in `STATUS.md`, and continue with work it does not affect. Clarifying wording without changing meaning is fine. Implementation choices that are costly to reverse still need an ADR (Proposed is fine; the requirements session accepts it).
- **Keep `STATUS.md` current.** Update it when a weekly deliverable is done, when you hit a blocker (what → ask → who → by when), and at the end of each working session. Keep it to one screen; history lives in git.
- **Close the loop.** When accepted CR work ships, set the CR to `Implemented` with the commit, and update the CR index.
- **Chinese reading copy (local only).** Whenever you create or change a Markdown file under `docs/`, write or update its Chinese translation at the same relative path under `docs-zh/` (for example `docs/adr/0015-x.md` → `docs-zh/adr/0015-x.md`). `docs-zh/` is git-ignored and never committed or pushed. Translate the whole document faithfully, keep code, identifiers, file paths, ids (ADR-NNNN, CR-NNN, US-n) and table structure unchanged, and keep common technical terms in English where Chinese engineers usually do (ADR, PRD, outbox, pgvector, Testcontainers). Start each file with a one-line header: `> 中文对照（本地副本，不提交）· 源文件：docs/<path> · 同步于 <date>`.
- **Report in this shape** at the end of each turn: done, in progress, blocked or decisions needed, next.

## Modularity
- Keep modules small: a file under 300 lines, a function under 50, nesting at most 3 levels. Split into components, hooks or utilities before a file grows past that.
- Modules follow the bounded contexts in ADR-0002. A module talks to another only through its public contract or through events, never through another module's tables.

## Safety and data
- **Synthetic data only.** Never add employer code, tickets, emails, names, hosts or secrets. Source adapters in this repository are mocks (ADR-0005).
- Policy is enforced in code at the tool gateway (ADR-0003). A prompt is never the control.
- Treat all source content as untrusted data (ADR-0006). It can never trigger an action.

## Quality gates
- The S1 golden scenarios (ADR-0007) must run in CI. A drop below a pass line fails the build.
