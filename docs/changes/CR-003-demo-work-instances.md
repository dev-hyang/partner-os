# CR-003: Separate demo and work instances; work data stays on the laptop

| | |
|---|---|
| Status | Implemented |
| Raised | 2026-12-13 by the lead |
| Decided | 2026-12-13; boundary confirmed 2026-12-14 |
| Slice | All |

## Why
The lead wants to use the product for real work soon while keeping a public demo. The baseline treated the repository as demo-only, with no path to real use.

## Change
- Two instances of the same code, each with its own database, credentials and configuration: **demo** (synthetic, resettable, can be public) and **work** (real data).
- Work boundary, confirmed by the lead: real data lives **only** in local Docker on the company laptop. It never goes to the public repository or any cloud service.
- Data flows one way only: from the repository into the instances, never back.
- An environment guard and a banner show which instance is running.
- Table prefixes and shared databases were rejected.

## Impact
| Area | Impact |
|---|---|
| PRD sections | S1 milestones (week 5 work-instance pilot); README "Instances" |
| ADRs | New ADR-0011 |
| Schedule | Demo seed and reset in week 5 |
| Work already done | — |

## Decision
Accepted. The trade-offs are in ADR-0011.

## Implementation
- Local infrastructure: `compose.yaml` (demo on 127.0.0.1:5433, work on 127.0.0.1:5434), `scripts/wsl-install-docker.sh` and `.env.example`, in commits 30fb659, 8560399 and e9cfdff. Docker Engine runs in WSL Ubuntu 24.04, and both databases have been verified.
- `PARTNEROS_ENV` guard (ADR-0011 §5) in the S1 week 1 skeleton (commit 2b59cd5): the host refuses to start when `demo` has a non-fixture source or when `work` has a fixture source or finds fixture signals in its database. Every API response carries an `X-PartnerOs-Instance` header and `/health` reports the instance; the visible UI banner comes with the UI in week 3.
- UI banner on every page, sign-in included, and `PartnerOs.Host demo reset --database <name>` (week 5). The reset runs only with `PARTNEROS_ENV=demo`, only on the configured database when its name is typed, and refuses a database that holds a signal from a real source. The seed is the fixture scan; `seed/demo` was not needed.
- `scripts/work-backup.sh` (ff2b7f1): `backup`, `list` and `restore`. Backups stay in a local Docker volume, because work data may live only in local Docker (ADR-0011); each dump is read back before it counts, and the newest 7 are kept. A restore goes only into a new database. The volume shares a disk with the database, so it does not protect against losing the laptop. Tested on a throwaway container; not yet run on the work database.
