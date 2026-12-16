# CR-008: Decide "unsure" from measured signals, not only the model's self-reported confidence

| | |
|---|---|
| Status | Implemented (9cb0341) |
| Raised | 2026-12-16 by build session S1 |
| Decided | 2026-12-16, requirements session |
| Slice | S1 |

## Why

PRD S1 US-2 says an item goes to `needs_human` when "the classifier is unsure (confidence < 0.6)". This is now built: the classifier returns a 0–1 `confidence` (prompt `s1-classify-v3`), and a valid answer below `Triage:Classifier:NeedsHumanBelow` (default 0.6) reaches the queue as `needs_human` with reason `low_confidence`, with no urgency and no automatic link.

Measured on the golden set with `qwen3.8-27b` (2 runs, 51 kept signals each), the model never reports a confidence below 0.85, so the 0.6 rule never fires:

| | Run 1 | Run 2 |
|---|---|---|
| Values reported | 0.85 ×7, 0.90 ×5, 0.95 ×39 | 0.85 ×7, 0.90 ×4, 0.95 ×40 |
| Mean on requests when wrong on type or urgency | 0.916 (19 answers) | 0.917 (21 answers) |
| Mean on requests when right | 0.938 (24 answers) | 0.941 (22 answers) |
| Answers below 0.90: wrong / right | 5 / 2 | 6 / 1 |
| Answers below 0.95: wrong / right | 8 / 4 | 8 / 3 |
| `mr:m05` (the golden case where `needs_human` is expected) | 0.90 | 0.90 |

The low end carries some signal: answers at 0.85 are mostly wrong. But they hold only 5–6 of about 20 mistakes per run, the sample is 7 answers, and the one case the golden set expects a human for is not among them. The acceptance criterion is met as written; at 0.6 its intent (unsure items reach a human) is not met at all.

## Change

Define "unsure" for US-2 so that the eval can show it works. Options for the requirements session:

1. **Keep US-2 as written** (0.6). With this model, `needs_human` then comes only from validation failures and refusals; the stored confidence is a reviewer hint. No further work.
2. **Set the threshold per model from the eval.** For `qwen3.8-27b`, 0.9 would send about 14% of kept signals to a human and catch about a quarter of the mistakes, at the cost of 1–2 right answers per run. The threshold is already a setting (`Triage:Classifier:NeedsHumanBelow`, later the Classification tab, PRD §5.6); the change is that US-2 names a measured target instead of 0.6. More golden cases are needed before trusting a number from 7 answers.
3. **Add deterministic "too little to triage" rules**, for example a body under a minimum length with no reference, or a signal that is only a link. This targets `mr:m05`, but the golden set has one such case, so more cases come first.
4. **Use agreement as the signal.** Classify twice (or with a second model) and send disagreement on type, urgency or the duplicate to a human. This doubles the classify cost per signal (ADR-0015 §7).

Whichever is chosen, add the success measure to the eval: `low_confidence_catches` (the share of withheld answers that would have been wrong) and `confidence_when_wrong` are already reported.

## Impact

| Area | Impact |
|---|---|
| PRD sections | S1 US-2 (definition of unsure); §4 metrics if a needs_human target is added |
| ADRs | none for options 1–3; option 4 changes ADR-0015 §7 (cost per signal) |
| Schedule | option 1: none; option 2: a config change plus new golden cases; option 3: about 1 day plus new golden cases; option 4: about 2 days |
| Work already done | reused: the confidence field, the threshold, the `low_confidence` path and both eval metrics |

## Decision

Accepted, as a combination of options 3 and 2; option 1 is the state until the work lands; option 4 is deferred. The model's self-reported confidence is poorly calibrated (it clusters at 0.85–0.95 and barely separates right from wrong), so it cannot be the only test. The acceptance criterion passed as written while its intent failed, the same pattern as CR-007.

1. **Golden cases first.** Add about 15 invented cases where `needs_human` is the expected label (too short, link only, unclear reference, two requests in one, mixed languages, self-contradicting), plus short-but-triageable counter-examples so the rules do not over-route. Split them between the tuning and hold-out sets.
2. **Rules (option 3)** as the first test: reason `insufficient_info`, model-independent.
3. **Per-model threshold (option 2)** as the second test: set from the eval on the tuning set, checked on the hold-out set, re-measured when the model changes, and recorded in STATUS.md.
4. **Option 4 (two-call agreement)** is deferred: try it on a subset only if 2 and 3 still miss many mistakes, and decide on measured value against the doubled calls.

Applied: PRD S1 v0.6 (US-2 and a §4 `needs_human` routing metric: ≥ 0.5 / ≥ 0.8 / ≤ 20% as starting targets, recalibrated after the first full run).

## Implementation

Build session S1, in order: golden cases → `insufficient_info` rules → threshold for the current model from the eval → the §4 routing metrics per reason in the eval report. Then set this CR to Implemented with the commit.

Done in 9cb0341 (2026-12-16):

- **Golden cases.** 15 `needsHuman` cases and 5 short-but-triageable counter-examples (80 signals, 12 dev / 8 holdout); listed in `eval/README.md`.
- **Rules.** `insufficient_info:too_short` (under 8 words with no issue or MR key; email counts its subject; tracker items never) and `insufficient_info:link_only`. They run on every kept signal whatever the model answered, because the model called 4 of the 6 short cases noise with 0.95 confidence. The cost is 3 chatter or injection signals routed per run.
- **Threshold.** `NeedsHumanBelow` lives on the model's catalog entry; `qwen3.8-27b` with prompt `s1-classify-v3` = 0.8, the highest value under 20% routing on dev. Recorded in STATUS.md.
- **Metrics.** `needs_human_rate`, `needs_human_justified` and `needs_human_caught`, each broken down by reason.
- **Result on holdout (3 runs).** Justified 0.67–0.71 (target ≥ 0.5). Caught 0.50 (target ≥ 0.8). Rate 23–27% (target ≤ 20%; 23% of holdout is gold `needs_human`). The misses are two or more requests in one, mixed languages and self-contradicting signals that the model answers with 0.85–0.95 confidence. Whether to trial option 4 on those kinds or recalibrate the targets is open in STATUS.md. Details in `docs/benchmarks/classifier-model-comparison.md`.
