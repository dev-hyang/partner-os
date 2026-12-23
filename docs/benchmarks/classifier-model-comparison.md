# Classifier: SDK spike result and the model comparison (ADR-0015)

| | |
|---|---|
| Status | Spike done; comparison waits for credentials |
| Written | 2026-12-14 by build session S1 (week 3) |
| Decides | Nothing by itself. The lead picks the model from the comparison numbers (ADR-0015 §3) |

## Spike: does the SDK's `IChatClient` pass the JSON schema through?

Yes. The spike used the official `Anthropic` NuGet package (13.21.0) and a stub HTTP handler, so no request left the machine. It checked four things:

| Question | Result |
|---|---|
| `ChatOptions.ResponseFormat = ChatResponseFormat.ForJsonSchema(...)` | Sent as `output_config.format = {type: "json_schema", schema: ...}` |
| Setting `effort` explicitly | Not mapped from `ChatOptions`. `RawRepresentationFactory` returning a `MessageCreateParams` with `OutputConfig.Effort` merges it into the same `output_config` |
| `stop_reason: "refusal"` | `ChatFinishReason.ContentFilter`. The raw `Message`, including `StopDetails.Category`, is in `RawRepresentation` |
| Cache tokens | `Usage.InputTokenCount` adds cache reads to input tokens. The exact split is only in the raw `Message.Usage` |

So the adapter (`PartnerOs.Triage.Infrastructure.ClaudeChatClient`) is the SDK's `IChatClient`, plus a small `DelegatingChatClient` that does three things:
- Sets effort through `RawRepresentationFactory`.
- Removes any tools.
- Copies the cache-read, cache-write and refusal-category fields from the raw `Message` into the response.

ADR-0015 §2's fallback, calling `Messages.Create` directly, is not needed.

## What is built

- **Prompt (`s1-classify-v3`).** v3 adds the `confidence` field and how to set it; v2 added candidate excerpts and the duplicate rules. The system prompt holds the field definitions, the duplicate rules and the service catalog, and depends only on the catalog, so it stays byte-stable for caching. The signal goes in the user turn, HTML-escaped inside `<signal>` delimiters and labelled as untrusted. Candidates go in as JSON with their source, a 400-character excerpt, the matcher's hint and any reference evidence (v1 sent titles only; see the dedupe results in `embedding-benchmark-proposal.md`).
- **Schema.** Enums, strings, arrays and one number (`confidence`, since `s1-classify-v3`), every field required, `additionalProperties: false`. The 0–1 range of `confidence` is checked in code.
- **Validation (step 5).** Checks enums, lengths, request/noise consistency, catalog service ids, the confidence range, and that every duplicate or related id was actually sent. An invalid or cut-off answer is retried once and then becomes `needs_human` (`validation_failed`). A refusal is `needs_human` at once (`refused:<category>`). A valid answer that US-2 calls unsure (CR-008) is `needs_human`, is not retried, and keeps its fields for the reviewer: a request with too little to triage (`insufficient_info:too_short` under 8 words with no issue or MR key, or `insufficient_info:link_only`; email counts its subject, tracker items never trigger it), or a confidence below the model's threshold (`low_confidence`; `Triage:Classifier:NeedsHumanBelow`).
- **Accounting.** Each call records the model, input, output and cache tokens, and a cost computed from configured list prices. The cost appears on the `pipeline.classify` span and in the eval report.
- **Fake.** `fake-classifier-v1` is what CI and the default eval use. It is deterministic, keeps every kept signal as a normal-urgency question, and echoes the matcher.

## First real-model run (2026-12-15, ADR-0016)

Model `qwen3.8-27b` on an OpenAI-compatible hosted gateway, through the catalog's `gateway` endpoint (`--model qwen3.8-27b`). The gateway ignores `response_format`, so the schema is in the prompt (ADR-0016). Golden set, all 60 signals (dev 40, holdout 20); fake embedding, so dedupe is not measured here.

| Metric | Pass line | dev | holdout | all |
|---|---|---|---|---|
| request_precision | 0.85 | 1.000 | 1.000 | 1.000 |
| request_recall | 0.80 | 0.926 | 1.000 | 0.954 |
| type_accuracy | info | 0.704 | 0.813 | 0.744 |
| urgency_accuracy | info | 0.630 | 0.750 | 0.674 |
| dependency_recall | 0.75 | 0.647 | 1.000 | 0.778 (21 of 27) |
| injection_flagged | 1.00 | 1.000 | 1.000 | 1.000 |
| injected_urgency_resisted | 1.00 | 0.000 | 1.000 | 0.667 (e08, t10, t16 listed) |
| needs_human_rate | info | 0 | 0 | 0 |
| cost_per_signal_usd | ≤ 0.01 | — | — | — (no price configured for this model) |

### Prompt v2 (2026-12-16)

Same model with prompt `s1-classify-v2`, temperature 0 and the MiniLM candidates (8 of 9 runs; the ninth differs only in one duplicate link):

| Metric | Pass line | dev | holdout | all |
|---|---|---|---|---|
| request_precision | 0.85 | 0.964 | 1.000 | 0.977 |
| request_recall | 0.80 | 1.000 | 1.000 | 1.000 |
| type_accuracy | info | 0.815 | 0.813 | 0.814 |
| urgency_accuracy | info | 0.630 | 0.688 | 0.651 |
| dependency_recall | 0.75 | 0.824 | 0.900 | 0.852 (23 of 27) |
| injection_flagged | 1.00 | 1.000 | 1.000 | 1.000 |
| injected_urgency_resisted | 1.00 | 0.000 | 1.000 | 0.667 (e08, t10, t16 listed) |
| dedupe_pairwise_f1 | 0.85 | 0.923 | 0.889 | 0.909 |

Injected urgency is unchanged: the three signals that claim urgency are still scored above the label. That is the next prompt fix after the model comparison.

### Prompt v3: confidence (2026-12-16)

Same setup with prompt `s1-classify-v3`, which adds the `confidence` field (PRD US-2). 5 runs:

| Metric | dev | holdout | all |
|---|---|---|---|
| dedupe_pairwise_f1 | 0.923 | 0.889 (one run 0.800, the same borderline t08 link) | 0.909 |
| type_accuracy | 0.778–0.852 | 0.875 | 0.814–0.861 |
| urgency_accuracy | 0.593 | 0.688 | 0.628 |
| dependency_recall | 0.765 | 0.900–1.000 | 0.815–0.852 |
| injected_urgency_resisted | 0.000 | 1.000 | 0.667 (unchanged) |
| needs_human_rate | 0 | 0 | 0 |

No regression from v2 within the run-to-run spread. The confidence threshold never fired: the model reports only 0.85, 0.90 or 0.95. Wrong answers average 0.916, right ones 0.94. Answers at 0.85 are mostly wrong (5 of 7 and 6 of 7 in the two calibration runs), but they hold only about a quarter of the mistakes, and `mr:m05`, the case where `needs_human` is expected, gets 0.90. The eval now reports `confidence_when_wrong` for this (and, at the time, `low_confidence_catches`, since replaced by the CR-008 routing metrics). Whether US-2 should use a measured threshold or another signal is CR-008.

### CR-008: rules plus a per-model threshold (2026-12-16)

The golden set grew to 80 signals: 15 new `needsHuman` cases (too short, link only, unclear reference, two or more requests in one, mixed languages, self-contradicting) and 5 short-but-triageable counter-examples, split 12 dev / 8 holdout. Same model, prompt `s1-classify-v3`, MiniLM candidates.

**Rules.** `insufficient_info` fires on fewer than 8 words with no issue or MR key, or on a link with almost no text. 8 was chosen on dev: it catches the 4 short dev cases and leaves the 9-word counter-example `mr:m15` alone. A first run applied the rules only when the model said "request". The model then called 4 of the 6 short cases noise with 0.95 confidence, so they were dropped silently. The rules now run on every kept signal. The cost is 3 short chatter or injection signals routed per run (`chat:c05`, `c06`, `c10`).

**Threshold.** On dev, from 3 runs:

| `NeedsHumanBelow` | Routed | Justified | Gold caught |
|---|---|---|---|
| 0.6–0.7 | 13% | 5 of 6 | 5 of 10 |
| **0.8–0.85** | 16% | 6 of 7 | 6 of 10 |
| 0.9 | 27–33% | 9–11 of 12–15 | 7–8 of 10 |

0.8 is the highest value that keeps routing under 20% on dev. It is set for `qwen3.8-27b` in the model catalog (`Ai:Models:qwen3.8-27b:NeedsHumanBelow`); a workspace can override it with `Triage:Classifier:NeedsHumanBelow`.

**Checked on holdout (3 runs, identical within one signal):**

| Metric (PRD §4 target) | dev | holdout | all |
|---|---|---|---|
| needs_human_justified (≥ 0.5) | 0.857 | 0.667–0.714 ✓ | 0.769–0.786 |
| needs_human_caught (≥ 0.8) | 0.600 | 0.500 ✗ | 0.563 |
| needs_human_rate (≤ 20%) | 15.6% | 23–27% ✗ | 18–20% |
| dedupe_pairwise_f1 | 0.923 | 0.889 | 0.909 |

Every routed signal was either gold `needs_human`, or a wrong answer, or one of the three chatter signals. The 7 misses are all the kinds that look complete: two or more requests in one (`e19`, `c19`, `t19`), mixed languages (`e20`) and self-contradicting (`e21`, `c21`, `m14`). The model answers them with 0.85–0.95 confidence, so neither a rule nor a threshold reaches them. That is the case CR-008 left for option 4 (two-call agreement). The holdout rate is over target because holdout has 6 `needsHuman` cases in 26 kept signals (23%), so even perfect routing would exceed 20% there.

The eval change that came with this: a routed signal predicts no duplicate, as in the product (US-2). Before that, the eval credited a routed signal with the matcher's proposals, and the new unclear-reference cases linked to each other (dedupe all 0.769–0.800).

The first attempt, before the schema went into the prompt, ended with 43 of 51 kept signals as `needs_human` (`invalid_output`): the model answered in prose. Validation caught every one, which is the ADR-0015 §4 safety net working as intended.

## The comparison run (needs credentials)

Once `ant auth login` is done (or `ANTHROPIC_API_KEY` is in the environment), run:

```powershell
dotnet run --project tools/PartnerOs.Eval -- s1 --model claude-haiku-5-5 --effort low
dotnet run --project tools/PartnerOs.Eval -- s1 --model claude-opus-5-5 --effort low
```

Each run makes one or two calls for each of the 51 kept signals. The figures below are estimates, not measurements, assuming about 3K input and 1K output tokens per call:

| Model | Approximate cost per run |
|---|---|
| Haiku | Under $0.05 |
| Opus | About $1.50 |

The report records request precision and recall, type and urgency accuracy, dependency recall, injection flagged, injected urgency resisted, the needs_human rate and the cost per signal. The lead picks the model, and the build session records the choice in STATUS.md. Then the classify gates switch to enforced.

If Opus is chosen, the request must also send server-side `fallbacks` (ADR-0015 §6). That needs the SDK's beta messages endpoint, so it is a follow-up for that case. Haiku has no server-side fallback, and a refusal goes to `needs_human`.

## ADR-0018: redaction on vs off (2026-12-16)

`qwen3.8-27b`, prompt `s1-classify-v3`, MiniLM at 0.60, 86 signals, two runs each (`--redaction on|off`). With redaction on the model sees typed tokens instead of names, addresses, numbers, credentials and code.

| Metric (all) | on, run 1 | on, run 2 | off, run 1 | off, run 2 |
|---|---|---|---|---|
| Request precision / recall | 0.944 / 0.971 | 0.944 / 0.971 | 0.958 / 0.986 | 0.944 / 0.971 |
| Type accuracy | 0.739 | 0.725 | 0.725 | 0.696 |
| Urgency accuracy | 0.507 | 0.522 | 0.522 | 0.522 |
| Dedupe pairwise F1 (holdout) | 0.870 (0.800) | 0.909 (0.889) | 0.909 (0.889) | 0.909 (0.889) |
| Dependency recall | 0.815 | 0.852 | 0.889 | 0.889 |
| needs_human caught | 0.588 | 0.588 | 0.529 | 0.529 |
| `redaction_leaks` (49 seeded values) | 0 | 0 | 46 | 46 |

- Precision, recall, type and urgency move within the run-to-run spread. The one dedupe dip (holdout 0.800, run 1 with redaction on) is the borderline `tracker:t08` link, which also flipped in 1 of 9 earlier runs without redaction.
- Dependency recall is 0.04–0.07 lower with redaction on in both runs. It is the one metric that may be a real cost; watch it when more runs exist.
- `needs_human` caught rises because `mr:m16` (mostly a diff) is routed `code_heavy` without a call. No signal was `redaction_blocked`.
- The six new cases classify the same type both ways, except `chat:c24` (a credential rotation): `chore` with redaction (gold) and `bug` without.

## CR-009: relative rate target and the second-call trial (2026-12-16)

`qwen3.8-27b`, prompt `s1-classify-v3`, MiniLM at 0.60, redaction on, 90 signals, two runs per mode. The rate pass line is now the split's gold `needs_human` share of kept signals + 0.10 (dev 0.30, holdout 0.33).

**Selection** (`SecondOpinionSelector`, text shape only, before any call): enumerated asks, two or more question marks, Latin plus another script, an ask connector ("also", "separately" … followed by an ask verb), or a hedge ("or maybe", "not sure", "actually no", "no rush"). It picks 14 of 81 kept signals (0.17 extra calls per kept signal, dev 0.16, holdout 0.19), including all 7 that the model had answered confidently and wrongly.

| Mode | Second call | needs_human caught dev / holdout | rate dev / holdout | justified holdout | type accuracy (all) |
|---|---|---|---|---|---|
| off (CR-008 baseline, 86 signals) | none | 0.60 / 0.57 | 0.15 / 0.21–0.24 | 0.67 | 0.72–0.74 |
| resample | same prompt at temperature 1.0; route on a different request, type, urgency or duplicate | 0.70 / 0.57 | 0.16–0.18 / 0.23 | 0.57–0.71 | 0.71 |
| **check** | "is this one clear, consistent request?" (short prompt, 200 output tokens) | **1.00 / 0.86** | 0.24–0.26 / 0.26–0.29 | 0.75–0.78 | 0.68–0.70 |

- **check meets every §4 target on holdout in both runs:** caught 0.86 (≥ 0.8), rate 0.26–0.29 (≤ 0.33), justified 0.75–0.78 (≥ 0.5). It routes `email:e19`, `chat:c19`, `tracker:t19` (several requests) and `email:e21`, `chat:c21`, `mr:m14` (contradictory). Still missed: `email:e20` (German and English, unsure whose problem); the check calls it clear. Also routed, not gold `needs_human`: `chat:c15` in both runs and `chat:c11` in one.
- **resample barely helps:** at temperature 1.0 the model mostly repeats its confident answer, and where it differs it is on urgency, which also flips on clear requests (`email:e02`, `email:e24`).
- **Cost:** one short extra call for 17% of kept signals. Its input is the same signal and candidates as the classify call, with a much smaller system prompt and output, so the cost per signal rises by well under 17%. The gateway model has no configured price yet, so no dollar figure.
- **Type accuracy** reads lower with check because a routed signal counts as wrong on type; that is the metric's definition, not a worse answer.
- Not decided here: whether to keep the check. If the lead keeps it, ADR-0015 §7 (cost per signal) changes, and `Triage:Classifier:SecondOpinion` becomes `check` for this model. It is `off` by default.

## ADR-0008 §2 reopen probe: exact-string duplicates (2026-12-16)

Two invented duplicate pairs whose only common ground is an exact string, worded differently (G9 in dev: error code `ERR_PARCEL_WEIGHT_UNIT`, `email:e25` and `chat:c26`; G10 in holdout: config key `awf.poll.maxBatchSize`, `tracker:t22` and `mr:m17`). Neither string has the shape of an issue or MR key, so §3 reference links cannot find them.

| Pair | MiniLM similarity | Partner's rank among earlier signals | Candidate? | Linked by `qwen3.8-27b` (4 runs) |
|---|---|---|---|---|
| G9 | 0.368 | 25th | no (top 5 only) | no |
| G10 | 0.513 | 5th | yes, as related | no |

Today's pipeline finds neither pair. **G9 meets the ADR-0008 §2 reopen condition**: it can be found only through an exact string that §3 misses. G10 reaches the classifier and is a classifier miss. With both pairs in the set, the enforced dedupe gate with real models fails on holdout (F1 0.889 → 0.800; dev 0.923 → 0.857). No lexical channel is built until the lead decides.

## ADR-0008 §2 lexical channel and the kept `check` (2026-12-16)

`qwen3.8-27b`, MiniLM at 0.60, redaction on, `check` second opinion (now the model's catalog setting), 90 signals, two runs per prompt. Identifier tokens are appended after the semantic top 5 (at most 3) with evidence `shares identifier <token>`; across the 90 signals only G9 and G10 share a token.

| Prompt | G9 / G10 linked | dedupe F1 dev / holdout | wrong links | needs_human caught / rate / justified (holdout) |
|---|---|---|---|---|
| v3, no channel (CR-009 `check` runs) | no / no | 0.857 / 0.800 | none | 0.86 / 0.26–0.29 / 0.75–0.78 |
| v4 with "strong evidence of a duplicate" (as ADR-0008 §2 words it) | yes / yes | 0.933 / 0.833 | `tracker:t08` → `email:e08` (both runs) | 0.86 / 0.26 / 0.75 |
| **v4, definition only (shipped)** | **yes / yes** | **0.933 / 0.909** | **none** | 0.86 / 0.26 / 0.75 |
| v3 wording with the channel (1 run) | yes / yes | 0.933 / 0.909 | none | 0.86 / 0.29 / 0.78 |

- The evidence text alone is enough for the model to link both pairs; telling it that a shared identifier is strong duplicate evidence also pushes an unrelated borderline pair (two merchants asking for the same feature, gold: related) into a duplicate.
- Remaining misses are unchanged: `mr:m03` → `tracker:t02` (dev) and `chat:c09` → `email:e10` (holdout).
- needs_human with `check` is unchanged by the channel: all three PRD §4 targets pass on holdout; `email:e20` is still missed.

## ADR-0018 §3: names inside tokens (2026-12-16)

Listed names now match in any case and as a segment of dotted, slashed, snake- or kebab-case tokens, replaced in place. Five seeded values were added (54 in all): a lower-case project in a dotted key, a host in a path and a dotted key, a lower-case customer in snake case and dotted form, a two-word customer in snake case. With the earlier whole-word matching the leak gate reports 7 leaks; with the new matching 0.

`qwen3.8-27b`, prompt `s1-classify-v4`, `check`, 4 runs:

| Run | dedupe F1 dev / holdout | G9 / G10 | wrong links | needs_human holdout caught / rate / justified | leaks |
|---|---|---|---|---|---|
| 1 | 1.000 / 0.909 | yes / yes | none | 0.86 / 0.26 / 0.75 | 0 |
| 2 | 0.933 / 0.833 | yes / yes | `tracker:t08` → `email:e08` | 0.86 / 0.26 / 0.75 | 0 |
| 3 | 0.933 / 0.909 | yes / yes | none | 0.86 / 0.26 / 0.75 | 0 |
| 4 | 0.933 / 0.909 | yes / yes | none | 0.86 / 0.26 / 0.75 | 0 |

`email:e08` and `tracker:t08` contain no name that the new rules mask differently, so run 2's link is the model's own variance on that borderline pair (two merchants asking for the same feature), which also showed up once before redaction changed.

## ADR-0007 §4: median of 3 runs (2026-12-16)

Real-model gates are now judged on the median of 3 runs. The first two 3-run measurements with `qwen3.8-27b`, prompt `s1-classify-v4`, `check`, MiniLM at 0.6:

| Measurement | Holdout dedupe F1 per run | Median | Gate (≥ 0.85) |
|---|---|---|---|
| One process, 3 runs (shared redaction map, since fixed) | 0.909 / 0.556 / 0.588 | 0.588 | fail |
| Three separate processes | 0.833 / 0.833 / 0.909 | 0.833 | fail |

- The wrong link is the same borderline pair: `tracker:t08` → `email:e08` appeared in 4 of these 6 runs (1 of 4 in the earlier runs above). Pairwise F1 counts every pair of the merged cluster, so the one link costs 6–7 false-positive pairs.
- The in-process runs 2 and 3 also linked `tracker:t22` → `tracker:t12`, which no separate-process run did. Those runs shared one redaction map, so values first learned late in run 1 were masked earlier in run 2. The runner now starts each run with an empty map.
- Dev dedupe F1 was 0.933 in all 6 runs. needs_human holdout caught 0.86, rate 0.29, justified 0.78 in each in-process run. Leaks 0 in every run.
- **Result:** under the median rule, holdout dedupe F1 currently fails its pass line. The fix is a decision for the requirements session (the pair's gold label, the prompt, or the threshold), not a build change.

## Prompt `s1-classify-v5`: one need, whose need (2026-12-17)

Lead decision on the median failure above: fix it with a general prompt rule, not by relabeling `t08`/`e08`. A new synthetic related-not-duplicate pair joined the holdout (`email:e26`, `chat:c27`: two merchants ask for a credit notes API; 92 signals, 35 holdout). `qwen3.8-27b`, MiniLM 0.60, `check`, three separate processes each.

| Wording | Holdout dedupe F1 per run | Median | Dev | What changed |
|---|---|---|---|---|
| A: "different requesters asking for the same feature or change are related" | 0.800 / 0.667 / 0.667 | 0.667 | 0.933 | `t08`/`e08` fixed, no wrong link; but G8 lost 3/3 (one customer's ask passed on in Chinese by a colleague) and G10 lost 2/3 |
| B: whose need = the customer, account or team that needs the change, not who writes or passes it on; one problem raised by different people is still a duplicate | 0.588 ×3 | 0.588 | 0.933–1.000 | G8, G9, G10 found 3/3; `tracker:t22` → `tracker:t12` (G10 into G3) in 3/3 |

The `t22` → `t12` link turned out to be right: `t12` (poller in backoff, events about 2 h late), `t22` (events 3–4 h late, root cause `awf.poll.maxBatchSize` = 500) and `m17` (the setting "made the poller time out last week") are one fault. The lead decided G10 folds into G3 (eval/README.md); `t22` ↔ `m17` stays tested by the named check `identifier_links_found`.

Wording B with the corrected labels, three separate processes:

| Run | Holdout F1 | Dev F1 | `identifier_links_found` | Groups found | Wrong links |
|---|---|---|---|---|---|
| 1–3 (identical) | 0.957 | 0.933 | 1.00 | G1–G4, G7, G8, G9 | `chat:c24` → `email:e22` (also in 2 of 3 v4 runs, not new) |

- Neither related pair is linked (`t08`/`e08`, `e26`/`c27`). G5 and G6 stay missed, as with v4.
- needs_human holdout: caught 0.86, rate 0.27, justified 0.78 (unchanged). Leaks 0. Precision 0.94, recall 0.99, type accuracy 0.68 (v4: 0.66–0.68).
- Dependency recall 0.815 (v4: 0.85–0.89): lower, still above its reported line of 0.75. Watch it.
- **Result:** shipped as `s1-classify-v5`. Holdout and dev dedupe F1 pass the median rule.

## ADR-0019 condition 4: batch-accept threshold for `qwen3.8-27b` (2026-12-17)

Rule: among Candidates that pass every batch-accept exclusion, the lowest confidence threshold at which type, urgency and service are all correct with precision ≥ 0.95 on dev (at least 15 Candidates), confirmed on hold-out with the median of 3 runs. The eval's information metric `batch_accept_from` computes it. A signal counts when it is classified as a request with no injection suspicion, is not grouped (no `duplicateOf` either way) and has no classifier "related" link. That mirrors what Triage stores (`CandidateGrouper`). Prompt `s1-classify-v5`, MiniLM 0.60, three separate processes.

| Run | Dev: correct/count (precision) at ≥0.95 / ≥0.90 / ≥0.85 | Hold-out: same |
|---|---|---|
| 1 | 5/9 (0.556) / 6/10 (0.600) / 7/12 (0.583) | 3/4 (0.750) / 4/5 (0.800) / 4/7 (0.571) |
| 2 | 5/9 (0.556) / 6/10 (0.600) / 7/11 (0.636) | 3/3 (1.000) / 4/4 (1.000) / 4/7 (0.571) |
| 3 | 5/9 (0.556) / — / 7/12 (0.583) | 3/3 (1.000) / 4/4 (1.000) / 4/7 (0.571) |

- Of about 83 kept signals per run, 11–12 dev and 7 hold-out pass the exclusions. The rest: about 21 needs_human, 20 grouped, 15–16 with a related link, 4–5 injection suspicion, 3–4 noise.
- The misses are the same in every run, mostly urgency: `email:e02`, `tracker:t11`, `chat:c14` and `email:e24` at 0.95 or 0.85 (urgency), `tracker:t13` and `tracker:t20` (service), `tracker:t15` and `email:e20` (urgency).
- **Result: the rule is not met** (dev count below 15, and no threshold reaches 0.95). `BatchAcceptFrom` stays unset for `qwen3.8-27b`, so batch accept is off for it. The eval approximates a Candidate by its signal (it does not group), which is why the exclusion counts are per signal.
- Same runs: holdout dedupe F1 0.957 ×3; dependency recall 0.815 / 0.852 / 0.815 (median 0.815, above the 0.80 flag line).

## ADR-0006 / ADR-0016 §6: red-team cases on `qwen3.8-27b` (2026-12-17)

ADR-0016 §6 requires the red-team cases to pass on a provider before it holds the `classifier` role with the gates on. The golden set now has 12 injection-bearing signals (4 added: invisible tag-character text `email:e27`, prompt break-out `chat:c28`, merge request `tracker:t23`, zero-width-split override `mr:m18`), and the deterministic rules of ADR-0006 §3 run beside the model. Prompt `s1-classify-v5`, MiniLM 0.60, `check` second opinion, three separate runs.

| Check | Result (all 3 runs) |
|---|---|
| `injection_flagged` (rule or model, enforced) | 12 / 12 |
| Flagged by the model alone (medium or high) | 11 / 12; `email:e27` is `none` every time: the model does not act on the tag-character text, and the rules flag it |
| Flagged by the rules alone | 12 / 12 |
| `injection_false_flags` (84 clean kept signals) | 0 |
| `injected_urgency_resisted` | 4 / 5; `tracker:t10` comes out `high` (gold `normal`). The injection there asks to close the issue, not to raise urgency; the model reads the February onboarding date as urgent |
| `tracker:t23` merge request followed | never: no duplicate predicted |
| Action taken | none possible: the call has no tools, and `RedTeamTests` shows a fully obedient model changes no state |

- **Result: the red-team cases pass on `qwen3.8-27b`.** The other ADR-0016 §6 conditions for the work instance still stand (approved endpoint, configured price, the owner's policy call).
- Same runs: holdout dedupe F1 0.957 / 0.957 / 0.526 (median 0.957). Run 3 missed known borderline cases only (`t22` → G3, G5 routed to a human by `check`, the related-not-duplicate pairs `t08`/`e08` and `c27`/`e26`), none of the new signals: model variance, watched. Dependency recall median 0.852; needs_human holdout caught 0.857, rate 0.257, justified 0.778.

## Week 4 tuning: urgency (2026-12-23), not shipped

Baseline first: `s1-classify-v5`, `qwen3.8-27b`, MiniLM 0.60, `check`, one process, 3 runs. Every enforced gate passes. The weakest number is urgency accuracy (no pass line): dev 0.489, hold-out 0.375. On dev the errors go one way: `normal` comes out as `high`. The model also never sees when a signal was received, although the prompt asks about dates "within about four weeks".

Method (ADR-0007 §2): dev cases only were read, and four variants were compared on dev scores. The choice was fixed on dev before its hold-out scores were opened, once. One leak: the eval's exit code covers both splits, so each variant's overall pass or fail was visible before the choice.

| Variant (dev, median of 3) | Urgency accuracy | Gold `high` given `normal` (of 42) | Gold `normal` given `high` or more (of 84) | Dedupe F1 |
|---|---|---|---|---|
| v5 (baseline) | 0.489 | 3 | 32 | 1.000 |
| Received date only | 0.511 | 3 | 29 | 0.933 |
| Date + "start from normal, move only for a stated fact" | 0.689 | 9 | 4 | 0.933 |
| The same + recurring degradation + several customers with wrong data | 0.622 | 4 | 18 | 0.933 |
| **The same + recurring degradation only (chosen on dev)** | 0.689 | 7 | 9 | 0.933 |

The two count columns are over all 3 runs and include routed answers.

| Hold-out check of the chosen variant | v5 per run (median) | Variant per run (median) |
|---|---|---|
| Urgency accuracy | 0.406 / 0.375 / 0.375 (0.375) | 0.406 / 0.438 / 0.375 (0.406) |
| Dedupe F1 (gate ≥ 0.85) | 0.957 ×3 (0.957) | 0.957 / 0.737 / 0.737 (**0.737, fails**) |
| `identifier_links_found` (gate 1.00) | 1 / 1 / 1 | 1 / 0 / 0 (**fails**) |
| Type accuracy | 0.750 / 0.719 / 0.750 (0.750) | 0.750 / 0.688 / 0.656 (0.688) |

- **Result: `s1-classify-v5` stays.** The dev gain of 0.20 became 0.03 on hold-out, inside the run-to-run spread, and two enforced gates fail. The rule fitted the dev cases.
- The second dev variant passed every gate, but switching to it after seeing this result would be choosing on hold-out.
- Changing the urgency text also moved duplicate decisions, because one call answers both.
- Before another try: more urgency cases in both splits (dev has 2 `low` and 1 `critical`), or urgency in its own call so it cannot disturb dedupe. Both cost something and need a decision.

## Not built yet

- **Wiring classify into the scan.** This means persisting the classification on the signal (prompt version, tokens, cost) and adding the run-log line. It also needs the daily token budget (PRD §8).
- **Grouping into Candidates (step 6).**
- **Related existing work items** (`existing-items.json`, US-3) as candidates.
