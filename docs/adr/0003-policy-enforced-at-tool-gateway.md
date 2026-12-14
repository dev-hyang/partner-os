# ADR-0003: Enforce agent permissions at a tool gateway with L0–L3 risk levels

- Status: Accepted
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 US-4, §8; design doc §6.2

## Context

In the current `/partner` setup, permissions live in agent definitions (`tools` and `disallowedTools`), in prompt rules ("never above L1"), and in a PreToolUse hook that blocks production deploys. These work, but they are spread out, partly rely on the model's compliance, and are not testable as a unit. The OWASP LLM and agentic guidance names *excessive agency* and *prompt injection* as top risks. Their mitigations are controls outside the model.

## Decision

All agent-initiated side effects go through a single **Tool Gateway** in the Governance module:

1. **Identity.** Each agent role runs as a principal `agent:<role>@<version>`. Agents hold **no credentials**; the gateway holds them.
2. **Risk level per action.** The gateway decides the level from the action and its target, never from what the agent claims:

   | Level | Meaning | S1 default |
   |---|---|---|
   | L0 | Read authorized data; write drafts in Partner OS only | allow + audit |
   | L1 | Write in isolated areas (branch, sandbox) | deny (not used in S1) |
   | L2 | Write to shared external systems | deny → in S2: create an approval request |
   | L3 | Production impact or permission change | deny always (S2: dual approval) |

3. **Policy as code.** Policies are versioned C# rules or data files with unit tests. The decision for each call, `allow`, `deny` or `needs_approval`, is written to `AuditEvent` with the trace id.
4. **Budgets** (tokens, calls, wall time) per run and per day are enforced by the gateway. When a budget is exceeded, the run pauses.
5. Prompts may *describe* the rules to help the model, but no control depends on the prompt.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Central gateway + policy as code (chosen) | One testable choke point; complete audit | Every tool needs a gateway wrapper |
| Per-agent tool allow-lists only | Simple | Does not consider targets (environment); scattered |
| Prompt rules + hooks (status quo) | Already works in the CLI | Not enforceable server-side; hard to test |

## Consequences

- Positive: tests can prove, for example, that "no S1 path can perform an L2 action", and the red-team scenarios rely on this.
- Negative: an extra layer adds latency, which is negligible against LLM latency.
- Follow-ups: a policy unit-test suite; an audit view in the UI; in S2, approval requests produced by `needs_approval`.

## How we will know it was wrong

A side effect is found that did not pass through the gateway (an audit gap), or policy rules become too complex to test. In the second case, consider a policy engine such as OPA or Cedar.
