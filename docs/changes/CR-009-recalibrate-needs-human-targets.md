# CR-009: Recalibrate the needs_human routing targets

| | |
|---|---|
| Status | Implemented (052f017) |
| Raised | 2026-12-16 by the requirements session, from the CR-008 hold-out results |
| Decided | 2026-12-16, requirements session |
| Slice | S1 |

## Why

CR-008 added a §4 metric with three starting targets for `needs_human` routing on the hold-out set: ≥ 0.5 of routed items deserved it, ≥ 0.8 of gold `needs_human` cases are routed, and ≤ 20% of kept signals are routed. The first results with `qwen3.8-27b` (3 runs, 9cb0341):

| Metric | Result | Target |
|---|---|---|
| Routed items that deserved it | 0.67–0.71 | ≥ 0.5 ✓ |
| Gold `needs_human` cases routed | 0.50 | ≥ 0.8 ✗ |
| Share of kept signals routed | 23–27% | ≤ 20% ✗ |

The rate target is wrong by construction: 23% of the hold-out signals are gold `needs_human`, so even perfect routing cannot stay under 20%. A fixed share also breaks whenever the golden set's mix changes.

The catch target is right but not met. The 7 misses are all two-requests-in-one, mixed-language or self-contradicting signals, which the model answers with 0.85–0.95 confidence, so neither a rule nor a threshold reaches them.

## Change

- **Rate target:** the share of kept signals routed is at most the gold `needs_human` share of the same set **plus 10 percentage points** (on today's hold-out: ≤ 33%). It measures over-routing, not the set's mix.
- **Catch target ≥ 0.8: kept.**
- **Precision target ≥ 0.5: kept.**
- **Trial option 4 of CR-008, scoped:** a second classify call (same prompt, or a short "is this one clear request?" check) only for the signal kinds that get missed. A disagreement on type, urgency or duplicate routes the signal with reason `disagreement`. Measure catch, rate and the extra calls per signal on dev, confirm on hold-out, and report. The lead then decides whether to keep it. If kept, ADR-0015 §7 (cost per signal) is updated. Choosing the second call by signal kind must use only what is known before classification (for example length, number of question marks or asks, script mix), never the gold labels.
- The `needs_human` filter is not demoed until the catch target is met or the lead accepts the gap.

## Impact

| Area | Impact |
|---|---|
| PRD sections | S1 §4 `needs_human` routing row (v0.7) |
| ADRs | none now; ADR-0015 §7 only if the trial is kept |
| Schedule | the trial is about 1 day; it can run after the ADR-0018 redaction layer |
| Work already done | reused: the CR-008 rules, threshold and metrics; the eval rate check changes to the relative form |

## Decision

Accepted. The fixed ≤ 20% could not hold on a set that is 23% `needs_human`. The relative form keeps the intent: don't flood the queue beyond what deserves a human. The catch target stays, because missing real unclear items is the failure US-2 exists to prevent.

## Implementation

Build session S1: change the eval's rate check to "gold share + 10 points"; run the scoped option-4 trial and report the numbers in STATUS and `docs/benchmarks/classifier-model-comparison.md`. Then set this CR to Implemented with the commit.

Built in 052f017:
- The eval's `needs_human_rate` pass line is the split's gold `needs_human` share of kept signals + 0.10, shown as "≤ gold + 0.10".
- The trial: `SecondOpinionSelector` picks signals by text shape only (enumerated asks, two or more question marks, script mix, ask connectors, hedges): 17% of kept signals, including all 7 earlier misses. `Triage:Classifier:SecondOpinion` is `off` (default), `resample` or `check`; a disagreement routes as `disagreement:<detail>`. The eval has `--second-opinion` and the information metric `second_opinion_calls`.
- Results with `qwen3.8-27b` (2 runs per mode; `docs/benchmarks/classifier-model-comparison.md`): `check` ("one clear, consistent request?") meets the §4 targets on holdout: caught 0.86, rate 0.26–0.29 (≤ 0.33), justified 0.75–0.78. `resample` does not (caught 0.57). Still missed: `email:e20`.
- Open for the lead: keep `check` for this model (then ADR-0015 §7 changes and the setting becomes `check`), or drop it. The `needs_human` filter stays undemoed until then.
