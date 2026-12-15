# ADR-0016: Add an OpenAI-compatible classifier provider next to Claude

- Status: Proposed
- Date: 2026-12-15
- Deciders: Tech Lead (requirements session)
- Related: ADR-0015 (classifier, Claude API), ADR-0011 (environments and providers), ADR-0006 (untrusted content), ADR-0007 (eval gates)

## Context

- ADR-0015 chose the Claude API behind an `IChatClient` port and asked for a Haiku vs Opus comparison on the golden set before the classify gates switch on.
- That comparison is blocked on credentials. The developer's organization account on the Claude Console has the user role, which cannot sign in with `ant auth login` or create a key. A personal Console account is possible but not set up.
- The developer already has an account on an OpenAI-compatible hosted gateway that serves open-weight models (for example the Qwen family), used by another local tool. Its key lives in that tool's local settings file, outside this repository.
- ADR-0015 §8 already expects a second adapter for the work instance ("only the client class in the adapter changes"). ADR-0011 allows any provider for the demo; the work instance may use only an employer-approved provider and account.
- Known: Microsoft.Extensions.AI ships an OpenAI integration (`Microsoft.Extensions.AI.OpenAI`) that maps `ChatResponseFormat.ForJsonSchema` to `response_format: json_schema` and `ChatOptions.Instructions` to a system message (checked with a stub HTTP handler). Measured on 2026-12-15: the gateway used for the first run silently drops `response_format` (`json_schema` and `json_object`) and the vLLM-style `guided_json` and `structured_outputs` parameters, so the model answers in prose. With the schema written into the system prompt, it returns the JSON object.

## Decision

Add a provider `openai-compatible` to `Triage:Classifier`, next to `fake` and `claude`. It uses the same port, prompt, schema, validation, retry rule and accounting as the Claude adapter; only the client class differs.

1. **Adapter.** `OpenAiCompatibleChatClient` wraps `Microsoft.Extensions.AI.OpenAI` over the official `OpenAI` SDK. Config: `BaseUrl` (https only), `Model`. No tools are ever sent. Because gateways may ignore `response_format`, the adapter also appends the schema to the system prompt and removes a Markdown code fence around the answer. This is a prompt-level request, not a guarantee, so code validation (ADR-0015 §4) is what makes it safe: an answer that does not validate is retried once and then becomes `needs_human`. A non-empty `refusal` in the answer becomes `needs_human` with the reason `refusal:model_refusal`; the refusal text is not stored.
2. **Credentials without copying them.** `ApiKeySource` reads the key at run time from one field of a local JSON file that the operator names (`ApiKeyFile` + `ApiKeyField`, for example another tool's settings file), or from `PARTNEROS_LLM_API_KEY`. The key is never in this repository, `appsettings*.json`, logs, traces or error messages; errors name the file and the field only.
3. **Effort and price.** The effort setting applies to Claude only. A model with no entry in `Prices` records a null cost, shown as "—", until its price is configured.
4. **Default unchanged.** CI and the default config keep the fake classifier. ADR-0015's Claude adapter and model comparison stay as they are; this provider adds a third column to the comparison.
5. **Work instance.** Using this provider at work requires that the gateway and account are employer-approved (ADR-0011). That is the owner's call, recorded in the work instance's own config, never here.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| **OpenAI-compatible adapter, key read from a named local file** (chosen) | Unblocks real-model numbers today; one adapter covers many gateways (hosted or local, such as Ollama); the key is not copied anywhere | Schema adherence is prompt-only where the gateway ignores `response_format`, so it varies by model; a second SDK dependency; open-weight model quality must be measured, not assumed |
| Wait for Claude Console credentials | No new code | The classify gates stay off until the account question is solved |
| Copy the key into user-secrets | Standard .NET pattern | A second copy of the key to rotate and protect |
| Build a provider settings UI now (model, URL, key) | Friendly for non-developers | A product feature the PRD does not ask for yet; needs a CR and secure key storage |

## Consequences

- Positive: real-model eval numbers without a Claude account; a path for the work instance if its approved provider speaks the OpenAI API.
- Negative / accepted costs: one more package (`Microsoft.Extensions.AI.OpenAI` and the `OpenAI` SDK); results from open-weight models may differ in injection resistance, so the red-team cases must pass per provider.
- Follow-ups:
  - Run the golden set with the gateway model and record the numbers next to the Claude ones.
  - If a provider settings UI is wanted, raise a CR (PRD change).

## How we will know it was wrong

- The gateway model's schema adherence is poor enough that most signals end as `needs_human`.
- An injection case passes on this provider while it fails on Claude.
- Keeping two adapters costs more than it saves once Claude credentials exist.
