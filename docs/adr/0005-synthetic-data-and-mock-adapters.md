# ADR-0005: Synthetic data and mock adapters only in this repository

- Status: Accepted
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: ADR-0004; README "Data boundary"

## Context

The author's real requests come from employer systems: email, chat, tracker and merge requests. They contain customer names, internal hosts and proprietary details. The repository is a public portfolio piece. Employer data must not leave employer systems, and an internal deployment needs the employer's approval and security review.

## Decision

1. The repository contains **only synthetic data**: fictional companies, services, contracts and people. Names are pseudonyms. Domains use `example.com` / `example.org`.
2. Fixtures are written by hand or generated, then reviewed. They are **inspired by patterns** (for example "a client asks to change an invoice webhook field"), never copied or paraphrased from real messages.
3. Real-source adapters (`McpSource`) and any private configuration live outside this repository.
4. A CI check scans for secrets, for a blocklist of the employer's internal terms (kept locally, not committed), and for non-example email domains.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Synthetic only (chosen) | Safe to publish; reproducible evaluation | Risk of an unrealistically easy dataset |
| Anonymized real data | Realistic | Re-identification risk; still employer data; not allowed |
| Private repository with real data | Realistic | Not a portfolio; still needs employer approval |

## Consequences

- Positive: the project can be shown publicly and run anywhere.
- Negative: realism is limited. This is countered by deliberately hard scenarios (PRD §10) and held-out sets.
- Follow-up: a short guide in `eval/README.md` on writing realistic synthetic cases.

## How we will know it was wrong

The evaluation scores do not hold up when the system is tried privately on real data. In that case improve the synthetic set; real data still stays out of the repository.
