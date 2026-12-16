# ADR-0018: Redact before any third-party model call; re-identify only locally

- Status: Accepted (2026-12-16, requirements session)
- Date: 2026-12-16
- Deciders: Tech Lead
- Related: ADR-0003 (tool gateway, drafts need approval), ADR-0006 (untrusted content), ADR-0008 (local embeddings), ADR-0011 (instances; amended here), ADR-0012 (report narratives), ADR-0015, ADR-0016, PRD S1 §5.2

## Context

- The work instance reads real email, chat, tickets and MR comments. The classifier prompt (`ClassifierPrompt`) sends the author, the title, up to 6,000 characters of body, and excerpts of up to five other signals. Real excerpts contain names, email addresses, phone numbers and signatures, sometimes credentials or internal host names, and in MR comments source code.
- The employer's Claude platform account cannot be used for API access today (user role; no key). The only working provider is an OpenAI-compatible third-party gateway (ADR-0016).
- The lead's boundary: personal or sensitive data, and source code, should be read by an employer-approved model. Other content may go to a third-party gateway.
- Concrete values such as an address, a phone number or a token do not change the classification (type, urgency, service, duplicate). The model needs to know that a person or a customer is involved, and whether it is the same one as in another signal, not who it is.
- Embeddings run in-process (ADR-0008), so they never leave the device and can use the raw text.

## Decision

Every call to a model endpoint outside the device goes through a redaction layer that fails closed. Raw content stays in the local database. Model output is re-identified only locally, by code, and only into drafts.

1. **Where it applies.** A `RedactingChatClient` decorator wraps every `IChatClient` whose endpoint is not local. In the work instance it is mandatory: start-up fails if a non-local chat endpoint is not wrapped, or is not on the instance's `ApprovedEndpoints` list (ADR-0016 condition). In the demo instance (synthetic data, ADR-0005) it is on by default, so the eval measures it. Local ONNX embeddings are not redacted.
2. **Typed, consistent placeholders.** Values are replaced by typed tokens that stay the same across all signals of a workspace: `[PERSON_3]`, `[EMAIL_3]`, `[PHONE_1]`, `[CUSTOMER_2]`, `[HOST_4]`, `[ID_7]`, `[URL_2]` (a URL keeps its issue or MR key when it has one). The same person is the same token in the signal and in the candidate excerpts, so duplicate and "same customer again" judgments still work. The author field becomes a person token plus flags the model may use, such as `focus=true` from the focus-people list.
3. **What is detected.**
   - By pattern: email addresses, phone numbers, IP addresses, URLs, payment-card-like and national-id-like numbers, and credential formats (API keys, bearer and JWT tokens, private-key blocks, `password=`-style pairs, connection strings).
   - By list, from the work instance's own config and database, never this repository: team members and their aliases, every sender and recipient seen, customer names, internal host and domain names, project code names. List matching is case-insensitive and also checks each segment of dotted, slashed or snake-case tokens; a matched segment is replaced in place with the same consistent token (for example `[CUSTOMER_2].poll.maxBatchSize`), so the lexical channel (ADR-0008 §2) still sees a shared token (amended 2026-12-16). The leak check seeds such cases.
   - Code: fenced code blocks, diffs, stack traces and log dumps become `[CODE: <language>, <n> lines]`. The prose around them is kept.
4. **Secrets are never restored.** A detected credential becomes `[SECRET]` with no mapping entry. The local database keeps only a fingerprint (hash) of it, not the value, and the signal is flagged so the lead sees that a credential was shared in a message.
5. **Fail closed.**
   - Before sending, a second pass scans the **final outgoing payload** (signal plus candidate excerpts) with the pattern detectors. If anything is left, or the redactor throws, nothing is sent and the signal becomes `needs_human` with reason `redaction_blocked`.
   - A signal that is mostly code (more than half of its characters were replaced by `[CODE…]`) is not sent. It becomes `needs_human` with reason `code_heavy`.
6. **Mapping table.** The token-to-value map lives in the Triage schema of the instance's database (`triage.redaction_map`: workspace, token, kind, value), behind the same row-level security as the signals. It is never logged, exported, traced or sent anywhere.
7. **Re-identification is local and deterministic.** Model output (summaries, report narratives under ADR-0012) keeps the tokens when stored. Code replaces tokens with values only when it renders a draft for a person in the instance's UI: a queue item, a Confluence page draft or a message draft. A draft is sent only after the lead approves it (ADR-0003). An LLM never performs the re-identification, and a token with no mapping stays visible as the token.
8. **Audit.** Each outbound call records, on its trace and in the run log, the counts per kind that were replaced (for example `person: 3, email: 2, code: 1`) and any block reason. Values are never recorded.
9. **Accuracy is measured, not assumed.** The golden set gets invented cases that carry synthetic personal data, credentials and code. The eval runs with redaction on and off and reports precision, recall, type accuracy and dedupe F1 for both, plus a leak check that the outgoing payloads contain no seeded value. The leak check is a CI gate. The accuracy difference is reported, not gated.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| **Redact with consistent typed tokens, fail closed, re-identify locally** (chosen) | Unblocks real-model classification for the work instance; values that do not matter to the model never leave the device; duplicate judgment still works | Names and organisation terms depend on maintained lists; the business content itself still leaves the device; more code to test |
| Employer Claude only for the work instance | Simplest boundary | Not available today: the account cannot get API access |
| Blanket masking (`***`) | Simple | The model can no longer tell the same person or customer apart, which hurts duplicates and urgency |
| Local LLM for the work instance | Nothing leaves the device | Weaker classification on a laptop; another install (see ADR-0015 options) |
| No classification at work (`needs_human` mode) | No exposure | The product loses most of its value at work |

## Consequences

- Positive: the work instance can classify with the gateway model now. Personal values, credentials and code stay on the laptop. The same layer protects any later third-party use (S4 report narratives).
- Negative / accepted costs:
  - **Residual risk.** The business content (what broke, which system, what was asked) is still sent, because the classification depends on it. Names that are on no list can slip through. Redaction lowers the exposure; it does not remove it.
  - Whether the gateway may receive the redacted company content is the lead's call under the employer's policy and the gateway's retention and training terms. It is recorded in the work instance's own config (`ApprovedEndpoints`), never here.
  - The lists (members, customers, hosts) must be kept current in the work instance.
- Follow-ups:
  - Build `RedactingChatClient`, the detectors, `triage.redaction_map`, the outgoing-payload check, the start-up rule and the audit counts.
  - Add the synthetic PII, credential and code cases to the golden set, the on/off comparison and the leak gate.
  - Re-identification in the draft renderers when the review UI and S4 reports land.

## How we will know it was wrong

- The leak check finds a seeded value in an outgoing payload, or a real value is found in the gateway request log during a manual audit.
- Classification accuracy with redaction on drops by more than the eval's run-to-run spread.
- Most work signals end as `redaction_blocked` or `code_heavy`, so the layer blocks more than it protects.

## Implementation (S1 build, 2026-12-16)

Built in `src/Modules/PartnerOs.Triage/Redaction/`. What the code does where the decision leaves room, and where it narrows the decision:

- **Where redaction happens.** The classifier redacts the structured request (author, title, body, each candidate's title, excerpt and evidence) with one session per call, before the prompt is built, so the signal and its candidates share tokens. Signal ids, sources and matcher scores are not personal data and stay. `RedactingChatClient` then rescans the final payload (system prompt and messages) with the pattern detectors. A caller that does not redact first has its user messages redacted by the decorator itself. Streaming is refused through the layer.
- **Wrapped in the demo too.** With `Redaction:Enabled` (default true) every classifier client is wrapped, the in-process fake included, so CI and the eval measure the same path a real endpoint takes. The work instance refuses to start when a non-local endpoint is unwrapped or missing from `Ai:ApprovedEndpoints` (`EnvironmentGuard`, through Triage's `IOutboundModels` contract).
- **Token kinds.** The seven kinds of §2, plus `[PROJECT_n]` for code names, which §3 lists as a list detector but §2 gives no kind. IP addresses become `[HOST_n]`. A URL with an issue or MR key renders as `[URL_2: INT-104]` or `[URL_3: !17]`. Numbers continue per workspace and kind from `triage.redaction_map`; the triage lock (ADR-0017) serializes writers, and the primary key (workspace, token) backs it up.
- **People.** The author becomes a person token. A handle of two or more parts (`sam.ortiz`, or the local part of an address) also yields "Sam Ortiz" and "Sam" as aliases, so signatures and mentions get the same token, and later signals reuse it from the map. A one-word handle (`ops`, `support`) gets a token but no aliases: it is usually a role mailbox, and its words must stay words. Configured names and aliases match in any case, also as a segment of a dotted, slashed, snake- or kebab-case token, and a multi-word name also matches with its words joined by those separators (`tokyo_imports`); the segment is replaced in place (`[CUSTOMER_2].poll.maxBatchSize`), so a shared identifier stays shared for the lexical channel (ADR-0008 §2), which reads the raw text locally. Hosts are found the same way, with hyphens kept as part of the name (`/srv/relay-02/`, `relay-02.queue.depth`). Only first names guessed from a handle ("Will") stay case-sensitive, so the word "will" stays a word. Five seeded leak values cover these shapes (lower-case project in a dotted key, host in a path and a dotted key, lower-case customer in snake case and dotted form, two-word customer in snake case); with the earlier whole-word matching the leak gate reports 7 leaks. Configured lists live in `Redaction:Lists` (People, Customers, Projects, Hosts, Domains); the demo lists of the synthetic names are in `appsettings.demo.json`.
- **Secrets.** `[SECRET]`, no map entry; `triage.secret_fingerprints` keeps (workspace, signal key, kind, truncated SHA-256) and `classifications.secrets_shared` flags the signal. Migration `RedactionMap`.
- **Fail closed.** A redactor error → `needs_human` `redaction_blocked:error`; something left in the payload → `redaction_blocked:<kinds>` (kinds only); more than `Redaction:CodeHeavyRatio` (0.5) of the body replaced by `[CODE…]` → `code_heavy`. None of them calls the model.
- **Audit.** Per-kind counts on the classify span (`partneros.redaction.<kind>`) and summed per source in the run log (`redacted: email=2, person=5, secret=1`). Values never.
- **Eval.** Six golden cases carry synthetic card, phone, national-id, credential, host, code-name and code content (`email:e23`, `e24`, `chat:c24`, `c25`, `tracker:t21`, `mr:m16`, the last one expected `code_heavy`). `eval/scenarios/s1/seeded-pii.json` lists the seeded values; `redaction_leaks` counts those found in any recorded outgoing payload and is enforced at 0. `--redaction off` gives the comparison run (`docs/benchmarks/classifier-model-comparison.md`).
- **Not built yet.**
  - The focus flag of §2: there is no focus-people list yet.
  - Row-level security on `triage.redaction_map`: no table has RLS policies yet (ADR-0014 puts them in week 4, with auth); the table carries `workspace_id` for it.
  - Re-identification (§7): with the review UI and S4.
- **Known limits.** Names in free text that are on no list and are no author pass through, as the residual-risk consequence says. As §5 says, the rescan uses the pattern detectors; list values (people, customers, hosts, code names) are replaced in the first pass only, and the eval's leak check covers them.
