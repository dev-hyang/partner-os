# ADR-0010: Human roles, agent policy ceiling, and versioned settings

- Status: Accepted. §5 amended 2026-12-17 by ADR-0021: the phone signs in through the instance's Supabase project (TOTP required); the laptop keeps its local account.
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5.6, US-9, US-10; ADR-0003

## Context

- The tech lead wants to configure sources, schedules, agents and policy in the UI, and to invite members with different rights.
- Two kinds of principal act in the system: **humans** (owner, members) and **agents** (`agent:<role>@<version>`, ADR-0003). They need different models: humans get roles, and agents get a policy that is checked on every call.
- Settings that are too free become a hole in the controls. An Owner should not be able to "configure" an agent into L3 production writes in S1, even by mistake.

## Decision

1. **Human RBAC with four roles**: `owner`, `maintainer`, `member`, `viewer` (capability matrix in PRD §5.6). There is exactly one Owner per workspace, and ownership can be transferred. Permissions are checked server-side in a single `IAuthorizer` used by every endpoint. The UI reads the same capability set (`GET /me/capabilities`) to disable controls and explain why.
2. **Policy ceiling in code, settings below it.** The code defines the maximum each agent role may ever do: tools, risk level and budget. Settings can only **narrow** that: switch a tool off, lower a level, cut a budget. They can also **raise** an action's risk level, never lower it. A save that would exceed the ceiling is rejected. Raising a ceiling requires a code change with an ADR.
3. **Versioned settings.** Each tab is stored as a JSON document with a version. A save creates `SettingsVersion` (who, when, diff, snapshot) and an `AuditEvent`. An Owner can restore any version, and the restore is itself a new version. Runs record the settings version they used, so a run can be explained after the fact.
4. **Secrets never live in settings.** A source stores a `credentialRef` (a name in a secret store: user secrets or the OS keychain locally, a cloud secrets manager when hosted). The API never returns secret values. "Test connection" runs server-side and returns only ok or an error type.
5. **Authentication** in S1 demo mode is a single local account. The hosted work instance uses the company's OIDC identity provider, configured per deployment (ADR-0011). Roles are stored in Partner OS, not in the identity provider, so they stay portable.
6. **Disabled, not hidden.** Controls the user may not use stay visible and disabled, with an accessible reason. Pages the user may not open at all are hidden from navigation.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Fixed roles + code ceiling + versioned settings (chosen) | Simple to reason about and test; settings cannot weaken safety | Less flexible than custom roles |
| Custom roles and permission editor | Flexible | Overkill for 1–5 people; easy to misconfigure |
| Settings in config files (`appsettings`) | Familiar | Needs a redeploy; no per-change audit; no UI |
| Roles from identity-provider groups | Central management | Ties the demo to an IdP; harder to run locally |

## Consequences

- Positive: tests can assert the matrix (role × endpoint → allow or 403) and the ceiling (any settings document over the ceiling is rejected).
- Negative: adding a capability touches the authorizer, the matrix test and the UI capability map. This is intentional.
- Follow-ups: the capability matrix test; a settings JSON schema per tab; the restore flow; and a member-removal session invalidation (1-minute token lifetime or a revocation check).

## How we will know it was wrong

Teams ask for per-source or per-project permissions, such as "member X may only see project Y". That is the trigger to add resource-scoped grants on top of these roles.
