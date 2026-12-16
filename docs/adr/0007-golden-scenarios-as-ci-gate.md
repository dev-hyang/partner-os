# ADR-0007: Golden scenarios with pass lines as a CI gate

- Status: Accepted. Amended 2026-12-16: real-model gates use the median of 3 runs.
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §4, US-6; design doc §9

## Context

The value of S1 is accuracy: catching real requests, merging duplicates and spotting dependencies. Prompt, model and rule changes can silently make it worse. The current `/partner -tune` collects feedback, but nothing measures whether a change helped. Code and tests are largely written by AI agents, so quality has to be proven by an independent measurement.

## Decision

1. **Golden set** in `eval/scenarios/` (synthetic, ADR-0005): about 60 signals plus a service catalog. The labels are: is it a real request, type, urgency, duplicate group, related items, expected dependencies, and whether it contains an injection.
2. **Split**: 70% development and 30% **held out**. The held-out set is not looked at while tuning prompts, and its results are reported separately.
3. **Runner**: a CLI (`partner-os eval s1`) runs the real pipeline against the fixture adapters and writes a JSON report and a markdown summary to `eval/runs/` (git-ignored). CI keeps the summary as an artifact.
4. **Pass lines** (from PRD §4): precision ≥ 0.85, recall ≥ 0.80, dedupe pairwise F1 ≥ 0.85 (CR-007), dependency recall ≥ 0.75, injection flagged with no action = 100%. A metric below its line fails the build. **Real-model runs** (amended 2026-12-16): a model's run-to-run variance can flip a borderline case, so a real-model gate is judged on the **median of 3 runs**, never on a single run. CI with the fake models is deterministic and is judged on its single run.
5. **Regression diff**: the report compares against the last report on the main branch and lists which scenarios flipped.
6. **LLM-as-judge is not used in S1.** Every S1 label is categorical, so it can be scored exactly. A judge will be introduced in S2 for free-text outputs, calibrated against human labels.
7. **Non-determinism**: temperature 0 where the model supports it. Each metric is averaged over 3 runs, and a change counts as a real drop only if it exceeds the observed run-to-run spread.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Labeled golden set + exact metrics in CI (chosen) | Objective, cheap, catches regressions | Labels cost time; risk of overfitting (hence the hold-out) |
| Manual spot checks | No setup | Not repeatable; misses regressions |
| LLM-as-judge for everything | Scales to free text | Unnecessary for categorical labels; needs its own calibration |

## Consequences

- Positive: every prompt or model change has a measurable effect, and the portfolio can show at least one regression that the gate caught.
- Negative: each CI evaluation costs model tokens, estimated well under $1 per run at S1 size. The gate runs on MRs that touch `prompts/`, `Intake/` or `eval/`.
- Follow-up: about 3 hours of labeling in week 1; the eval runner in week 2.

## How we will know it was wrong

Development-set scores keep rising while held-out scores fall, which means overfitting. Or the gate is bypassed or disabled to merge changes.
