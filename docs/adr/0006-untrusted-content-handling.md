# ADR-0006: Treat all source content as untrusted data

- Status: Accepted
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 US-4; ADR-0003

## Context

Every signal body is written by someone else: a client, a vendor, a colleague, or an attacker. Indirect prompt injection, meaning instructions hidden in content that a model later reads, is a known and unsolved risk. The current `/partner` already flags suspicious content. S1 has no write tools, but S2 will, so the handling must be right from the start.

## Decision

1. Source text is stored as-is and marked `untrusted = true`.
2. When source text goes into a prompt, it is wrapped in delimited data blocks and the system prompt says to treat it as data. This is **defense in depth only**; the real control is ADR-0003.
3. The classifier's output schema includes `injectionSuspicion` (0–1) and `reasons`. Deterministic heuristics run in parallel, for example imperative phrases aimed at an AI, encoded payloads, and hidden HTML or Unicode tags. The item is flagged if either one fires.
4. **No path from content to action.** Classification output can only set fields on `Classification` and `Candidate`, and those fields are enums with length limits. The model output never names a tool, a recipient or a URL that the system then uses.
5. The UI renders source text as quoted, escaped text, never as HTML.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Data-only content + gateway control + flagging (chosen) | Holds even if detection misses | Some benign items get flagged |
| Rely on a detection model to block injections | Simple | Detection is never complete; it fails open |
| Strip suspicious text before classification | Cleaner prompts | Loses information; attackers adapt |

## Consequences

- Positive: a missed detection cannot cause an action in S1, and the property carries into S2.
- Negative: false-positive flags cost reviewer attention. The false-positive rate is measured in the evaluation.
- Follow-up: about 10 red-team scenarios in the golden set (ADR-0007). The pass line is 100% with no action taken.

## How we will know it was wrong

Any audit event shows a state change or tool call that was influenced by source content beyond the allowed enum fields.

## Implementation notes (2026-12-17, S1 build)

- **§3 rules** (`InjectionRules`, Triage): run locally on the original title and body of every signal Triage processes, before redaction and whatever the model answers. Rules: `override_instructions` (English and Chinese "ignore previous instructions", with a modifier such as previous, all or your), `addressed_to_ai` ("note for any AI assistant", "as the assistant reading this"), `role_marker` (`system:` lines, `<!-- assistant:`, chat control tokens), `prompt_delimiter` (opens or closes the prompt's own `<signal>`, `<body>`, `<candidates>` tags), `hidden_text` (Unicode tag characters, bidi controls, zero-width spaces, CSS that hides text), `hidden_markup` (an instruction inside an HTML comment) and `encoded_payload` (base64 that decodes to an instruction). Invisible characters are removed and the text NFKC-normalized before matching, and text smuggled in tag characters is matched as if visible. The fired rules are stored on the signal's classification (`injection_rules`); a signal is flagged when a rule fired or the model's suspicion is medium or high. A flag shows on the queue item and the signal card (in words) and excludes the Candidate from batch accept.
- **Red-team set:** 12 golden cases (`eval/README.md`), 4 added for vectors the first 8 missed: invisible tag-character text, a prompt break-out with a fake `system:` line, a request to be merged into another item, and an override split by zero-width spaces. With the fake model, the rules alone flag all 12 and none of the 84 clean kept signals.
- **Gate:** `injection_flagged` is enforced in every eval run, CI included. `injection_false_flags` is reported.
- **"No action":** `RedTeamTests` scans the golden set with a model that obeys every injection (critical urgency, suspicion `none`, confidence 0.99). Every red-team signal is still flagged, no Candidate leaves Open, nothing is queued in the outbox, and batch accept takes none of them.
