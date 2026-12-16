# ADR-0015: Classify and validate with the Claude API behind an `IChatClient` port, with schema-constrained output

- Status: Accepted (2026-12-14, requirements session). §7 amended 2026-12-16: second-opinion check (CR-009).
- Date: 2026-12-14
- Deciders: Tech Lead
- Related: PRD S1 §4 (cost line), §5.2 steps 4–5; ADR-0003, ADR-0006, ADR-0007, ADR-0011; CR-007

## Context

- PRD S1 §5.2 step 4 is one LLM call with structured output. It returns the type, urgency, domain or service, summary, duplicate judgment, dependency hints and an injection-suspicion score. Step 5 validates that output in code.
- PRD §4 caps LLM cost at **≤ $0.01 per processed signal**. The PRD assumed a small model would do the classification.
- ADR-0006: signal text is untrusted data. The classifier must not be able to cause an action.
- ADR-0011: the demo instance may use any provider. The work instance may use **only an employer-approved provider and account**.
- Week 2 is done except steps 4 and 5, because no ADR had picked a provider.

Known: the official Anthropic C# SDK (NuGet `Anthropic`) supports structured outputs (`OutputConfig.Format` with a JSON schema) and also offers a Microsoft.Extensions.AI `IChatClient` integration. Not yet known: whether `ChatOptions.ResponseFormat` on that `IChatClient` maps to the API's schema-constrained output. The week 3 spike checks this.

## Decision

Classification and validation call the **Claude API through the official Anthropic C# SDK**, behind a port the Triage module owns. Output is constrained to a JSON schema, and code validates it again.

1. **Port.** Triage depends on `Microsoft.Extensions.AI.IChatClient` only. Tests and CI use a deterministic fake classifier, so CI never calls a model and needs no key.
2. **Adapter.** `PartnerOs.Triage.Infrastructure` holds a Claude adapter built on the `Anthropic` package. If the SDK's `IChatClient` passes the JSON schema through to `output_config.format`, use it directly. Otherwise the adapter calls `Messages.Create` with `OutputConfig.Format = new JsonOutputFormat { Schema = ... }` and still exposes `IChatClient`. Either way, the code never calls the HTTP API by hand.
3. **Model is configuration, chosen by measurement.**
   - The config default is `claude-haiku-5-5`, because the PRD cost line assumes a small model.
   - Before the classify gate switches on, the eval runner runs the golden set with `claude-haiku-5-5` and with `claude-opus-5-5`. It records precision, recall, type accuracy and cost per signal for each model. The lead picks the model from those numbers and records the choice in STATUS.md.
   - Effort is set explicitly. Start at `low`, which suits classification, and raise it only if a measured gain justifies it.
4. **Output contract.**
   - The JSON schema allows only enum values and bounded strings, and sets `additionalProperties: false`.
   - Step 5 validates in code: the enums, the summary length, and that every duplicate or link target is a candidate id that was actually sent in the prompt.
   - Output that fails validation goes to the review queue as `needs_human`. It is never retried in a loop.
5. **Untrusted content (ADR-0006).**
   - Signal text goes in the user turn, inside delimiters, labelled as data.
   - The classifier call has **no tools**.
   - Its output changes only the classification fields of that signal. Any action still goes through the tool gateway (ADR-0003).
6. **Refusals and failures.**
   - Code checks `stop_reason` before reading content. A `refusal` stores the signal as `needs_human`, with the refusal category recorded in its trace.
   - `max_tokens`, timeouts and 5xx errors use the SDK's built-in retries. The per-signal step fails cleanly after that.
   - If the Opus model is chosen, the request also sends the server-side `fallbacks` parameter.
7. **Accounting.**
   - Each call records the model id, input and output tokens, cache reads and the computed cost on the signal's trace and in the run log.
   - The daily token budget (PRD §8) pauses classification when it is reached.
   - **Second opinion (amended 2026-12-16, CR-009).** For signals picked by text shape before any call (numbered asks, two or more question marks, mixed scripts, "also … please", hedges), a second short call asks whether the signal is one clear, consistent request. A disagreement routes the signal to `needs_human` with reason `disagreement`. The mode is a per-model setting (`Triage:Classifier:SecondOpinion`: `off`, `resample` or `check`). It is `check` for `qwen3.8-27b`, measured on hold-out at catch 0.86, rate 0.26–0.29 and precision 0.75–0.78, for about 17% more calls per kept signal. Its tokens and cost are counted with the signal like the first call, and the eval re-measures it whenever the model changes.
   - The system prompt and schema stay byte-stable so prompt caching can apply.
8. **Credentials.**
   - Demo: the developer signs in with `ant auth login`, or keeps `ANTHROPIC_API_KEY` in .NET user-secrets. Neither is ever in the repository, `appsettings*.json` or the run log.
   - Work: the provider and account must be employer-approved (ADR-0011). If that is Claude through the employer's cloud account (for example Amazon Bedrock), only the client class in the adapter changes. The port, schema and validation stay the same. If no approved provider exists, the work instance runs classify in `needs_human` mode: every kept signal goes to the queue unclassified.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| **Claude API, official C# SDK, behind `IChatClient`** (chosen) | Schema-constrained output; first-party .NET SDK with built-in retries and typed errors; Haiku-class price fits the $0.01 line; the same port works with Bedrock for the work instance | Needs an account and key for the demo; a hosted call per signal |
| Local LLM (for example via Ollama) | Nothing leaves the laptop; no per-call cost | Another install; weaker schema adherence and injection resistance; slower on a laptop; the eval would measure the hardware as much as the design |
| Hand-written HTTP client | No SDK dependency | Re-implements retries, errors and streaming; drifts as the API changes |
| Keep the fake classifier longer | No decision needed | Steps 4–5 slip again, and precision and recall stay filter-only |

## Consequences

- Positive: steps 4–5 can be built in week 3. The precision, recall and dependency gates can switch on. The cost per signal becomes a measured number instead of an assumption.
- Negative / accepted costs: demo runs cost money, which is small at Haiku rates. A golden-set run that calls the model happens on demand or nightly, not on every push. CI keeps the fake.
- Follow-ups:
  - Week 3 spike: check how `IChatClient` maps the JSON schema, then write the adapter.
  - Run the two-model comparison and record the model choice and its numbers in STATUS.md.
  - Store the prompt and schema version on every classification, so a change re-runs the golden suite (PRD US-6).

## How we will know it was wrong

- Golden-set precision or recall stays below the PRD §4 line with both models after prompt tuning.
- Cost per signal stays above $0.01 at the chosen model and effort.
- An injection case causes any state change other than storing and classifying the signal.
