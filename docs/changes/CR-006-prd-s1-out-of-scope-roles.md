# CR-006: PRD S1 §5.7 still lists multi-user roles and notifications as out of scope

| | |
|---|---|
| Status | Implemented |
| Raised | 2026-12-14 by the S1 build session |
| Decided | 2026-12-14 |
| Slice | S1 |

## Why
PRD S1 v0.3 added members, roles and a Notifications tab (§5.6, US-9, US-10; CR-002). §5.7 "Out of scope for S1" was not updated and still says: "Ticket creation in external trackers, notifications, outbound messages, mobile layout beyond basic responsiveness, SSO, and multi-user roles." Read literally, §5.7 contradicts §5.6, so a build session cannot tell which one wins. Building the Access module (members, roles) in week 1 follows §5.6.

## Change
Reword §5.7 so it no longer excludes what §5.6 includes. A suggestion:
- keep out of scope: ticket creation in external trackers, outbound messages, **email or chat** notifications (in-app run banners stay in S1, §5.4), mobile layout beyond basic responsiveness, SSO;
- remove "multi-user roles" (four fixed roles are in S1, ADR-0010); keep "custom roles or resource-scoped grants" out of scope.

## Impact
| Area | Impact |
|---|---|
| PRD sections | S1 §5.7 only (wording; no new work) |
| ADRs | none |
| Schedule | none |
| Work already done | Week 1 Access module (members, settings versions) already follows §5.6 |

## Decision
Accepted as suggested.

## Implementation
PRD S1 v0.4 §5.7 reworded (wording only, no new work).
