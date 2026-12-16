# ADR-0008: Duplicate and related-item matching with Postgres + pgvector

- Status: Accepted (2026-12-14, requirements session). §2 amended 2026-12-16: full-text + RRF deferred (measured; see §2); reopen condition met the same day, add-only lexical channel accepted. Partner OS is an internal tool at small scale, so pgvector in the existing Postgres is enough; no benchmark gate before accepting.
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5.2 step 3, US-1, US-3; ADR-0002

## Context

Deduplication and finding related items need similarity search across signals and existing items. The volume is small (thousands of items). Postgres is already the system database (ADR-0002). This is also the first hands-on retrieval work in the roadmap's RAG skill, which matters again in Demo 2.

## Decision

1. Store embeddings in a `vector` column with **pgvector** in the same Postgres database, using an HNSW index.
2. **Candidates: semantic top 5 plus deterministic references; the classifier decides.** The pgvector top 5, plus any signal linked by an explicit reference (§3), go into the classifier's context, and the classifier makes the final duplicate or related decision with a reason.
   - **Full-text search + reciprocal-rank fusion is deferred (amended 2026-12-16).** Measured on the golden set: every true pair's partner is already the first semantic candidate (10 of 10); equal-weight RRF pushed the cross-language pair G8 from 1st to 17th, out of the top 5, and fixed no miss. The remaining gap was the duplicate decision, which the classifier's judge closes (hold-out F1 0.889). Details: `docs/benchmarks/embedding-benchmark-proposal.md`.
   - **Reopen when** a golden case can only be found through an exact string (an error code, a contract name, a configuration key) that §3 references do not cover. Then add a lexical channel that only **adds** candidates: it never re-ranks or removes semantic ones.
   - **Reopened and accepted (2026-12-16).** Golden case G9 (two signals sharing the error code `ERR_PARCEL_WEIGHT_UNIT`; the partner ranks 25th by similarity) met the condition. Build the add-only lexical channel for **identifier-like tokens only**: error codes and constants (`UPPER_SNAKE`), dotted or slashed configuration keys and paths, and similar tokens with digits or separators, extracted locally and matched exactly (case-insensitive) against earlier signals of the workspace. Common words never match. Matches are appended after the semantic top 5 with the shared token as evidence, capped at 3, and stay local (the classifier sees them redacted, ADR-0018). The classifier prompt defines what a shared exact token is evidence of, without calling it strong evidence of a duplicate (golden case G10, where the partner was a candidate but was not linked). Amended 2026-12-16 from measurement: the "strong duplicate evidence" wording also linked two merchants asking for the same feature (gold: related), hold-out F1 0.833; the definition-only wording (prompt `s1-classify-v4`) found G9 and G10 with no wrong link, hold-out F1 0.909. Success: G9 and G10 found, and hold-out dedupe F1 back at or above 0.85 with no new wrong links.
3. **Deterministic links first**: explicit references (ticket keys, MR numbers, thread ids) link items without any model involvement.
4. **Embedding model: a small local multilingual model, run in-process** (ONNX Runtime) behind `IEmbeddingGenerator` (Microsoft.Extensions.AI). Candidates: `multilingual-e5-small` or `paraphrase-multilingual-MiniLM-L12-v2` (permissive licenses, 384 dimensions).
   - Local, because the work instance keeps real data on the laptop (ADR-0011): embeddings must not need a hosted API.
   - Multilingual, because the golden set has a cross-language duplicate (G8: English email and Chinese chat).
   - Model weights are downloaded once into a git-ignored folder, with the user's approval of the location. Tests and CI use a deterministic fake generator, so CI downloads nothing.
   - The dedupe numbers on the golden set are measured in the week 2 eval run and used for tuning (thresholds), not as an acceptance gate.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| pgvector in the system DB (proposed) | No new infrastructure; transactional with the data; SQL filters by workspace | Fewer features than dedicated vector databases |
| Dedicated vector DB (Qdrant and similar) | Rich features | Extra service to run; not needed at this scale |
| Full-text only | Simplest | Misses paraphrases across channels, a core S1 case |
| LLM-only comparison | No index | Cost grows with each pair compared; not scalable |

## Consequences

- Positive: retrieval and data share one store, so tenant (`workspaceId`) filtering lives in SQL, which is the same pattern needed for permission-aware RAG later.
- Negative: re-embedding is needed when the model changes. Store the model id with each vector and re-embed in the background.
- Follow-up: pick one of the two candidate models in week 2 (record the choice and its golden-set dedupe F1 in STATUS.md); HNSW index in the migration; re-embed job keyed on the model id.

## How we will know it was wrong

Dedupe F1 on the held-out set stays below 0.85 with hybrid matching, or latency exceeds the p95 target at the demo volume.

## Implementation (§2 lexical channel, 2026-12-16)

- `IdentifierTokens` (Intake) extracts identifier-like tokens locally: snake case with an underscore (`ERR_PARCEL_WEIGHT_UNIT`, `carrier_id`), three or more dotted or slashed segments (`awf.poll.maxBatchSize`, `charts/order-api/values-prod.yaml`), and words that mix letters and digits (`E40213`). It skips URLs, e-mail addresses, host names, issue keys (§3) and anything shorter than 6 or longer than 64 characters, and keeps at most 20 per signal.
- Tokens are stored lower-cased in `intake.signals.identifier_tokens` (GIN) and matched exactly. The candidate index returns signals that share one, like §3 references. The matcher keeps the semantic list as it is, adds the evidence `shares identifier <token>` to a listed candidate that shares one, and appends up to 3 more (`Intake:Matching:IdentifierMatches`).
- ADR-0018 masks no identifier shape, so the token reaches the model unchanged in the signal, the excerpt and the evidence (unit test).
- Prompt `s1-classify-v4` defines the evidence: "shares identifier ..." means both contain the same exact error code, constant, configuration key or path. **It does not call it strong duplicate evidence, unlike the decision above.** Measured with `qwen3.8-27b` (2 runs each): with that sentence, G9 and G10 are found but `tracker:t08` is wrongly linked to `email:e08` (holdout F1 0.833); with the definition only, G9 and G10 are found and nothing is wrongly linked (holdout F1 0.909, dev 0.933). The wording is open for the requirements session (STATUS).
