# ADR-0012: Reports are computed facts plus a grounded narrative

- Status: Accepted
- Date: 2026-12-14
- Deciders: Tech Lead
- Related: PRD S4; ADR-0006 (untrusted content), ADR-0007 (golden scenarios), ADR-0009 (schedules), ADR-0010 (settings versions)

## Context

Standup summaries, weekly reports and release reviews are read by people who will act on them. A wrong number, an invented status or a sentence that blames someone does real damage: people lose trust in the tool and stop using it. Asking a model to "summarize what the team did" from raw tickets and messages makes all of these likely, and it cannot be verified afterwards. Raw source text also carries injection risk (ADR-0006).

## Decision

1. **Two stages.** A **fact stage** turns source events into a `FactSet` with deterministic code: SQL and rules. A **narrative stage** uses a model to write sentences *from the FactSet only*.
2. **FactSet.** Each fact has an id, a type (`item_done`, `blocker_open`, `health`, `metric`, `dependency`, …), a typed value and evidence links. It records the settings version used. It is immutable; a recompute creates a new FactSet.
3. **Health colors, metrics, ages, counts and forecasts are facts.** The model never computes or chooses them.
4. **Structured narrative.** The model returns `sentences[]`, each with `text` and `factIds[]` (structured output). A **validator** rejects the output when:
   - a sentence cites no fact;
   - a cited fact does not exist;
   - a number, date or ticket key in the text is not in a cited fact;
   - a sentence ranks or compares people, or has a person as the subject of a negative status (a pattern list plus the tone eval set).

   On rejection: one retry with the validator's reasons, then fall back to template sentences.
5. **Template fallback.** Every report section has a template rendering from facts alone, so reports work with no model, over budget, or after a rejected narrative. Reports show which mode produced them.
6. **Snapshots.** A published report stores its FactSet id, narrative, model, prompt version and settings version. It is never edited in place; a correction publishes a new version.
7. **People's own words.** Standup notes written by a person are shown as written, attributed to them, and are not rewritten by the model.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Facts + grounded narrative + template fallback (chosen) | Verifiable; testable in CI; works without the model; injection surface small | More code than "just summarize"; narrative is plainer |
| Model summarizes raw data | Fast to build; fluent text | Invented numbers and statuses; unverifiable; injection risk; tone hard to control |
| Templates only, no model | Fully deterministic | Reads mechanically; patterns in release reviews need synthesis |
| External BI tool for the views (Metabase, Grafana) | Rich charts for free | Separate auth and permissions; cannot apply P2–P4; can be added later as a read-only view of facts |

## Consequences

- Positive: every claim in a report can be traced to data; regressions show up as validator failures in the eval run; the same FactSet feeds charts and text, so they never disagree.
- Negative: new report content first needs a new fact type and rule. This is intentional.
- Follow-ups: FactSet schema per report kind; validator with a number and key extractor; tone pattern list; template renderers; eval cases in PRD S4 §10.

## How we will know it was wrong

The narrative is rejected so often that most reports fall back to templates, or readers say the text adds nothing beyond the facts. Then simplify: drop the narrative for that report kind and keep the facts.
