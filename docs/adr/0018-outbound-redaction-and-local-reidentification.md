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
   - By list, from the work instance's own config and database, never this repository: team members and their aliases, every sender and recipient seen, customer names, internal host and domain names, project code names.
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
