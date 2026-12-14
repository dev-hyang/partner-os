# ADR-0008: Duplicate and related-item matching with Postgres + pgvector

- Status: **Proposed**. Accept after the week-1 benchmark.
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5.2 step 3, US-1, US-3; ADR-0002

## Context

Deduplication and finding related items need similarity search across signals and existing items. The volume is small (thousands of items). Postgres is already the system database (ADR-0002). This is also the first hands-on retrieval work in the roadmap's RAG skill, which matters again in Demo 2.

## Decision (proposed)

1. Store embeddings in a `vector` column with **pgvector** in the same Postgres database, using an HNSW index.
2. **Hybrid matching**: vector similarity combined with Postgres full-text search (for ids, contract names and error codes), merged by reciprocal-rank fusion. The top 5 candidates go into the classifier's context; the classifier makes the final duplicate or related decision with a reason.
3. **Deterministic links first**: explicit references (ticket keys, MR numbers, thread ids) link items without any model involvement.
4. **Embedding model**: chosen by a small benchmark on the golden set (dedupe F1, cost, latency). The options are a hosted embedding API or a local model served through the same `IEmbeddingGenerator` abstraction (Microsoft.Extensions.AI). The abstraction keeps the choice swappable.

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
- Follow-up: the week-1 benchmark; then accept this ADR or revise it.

## How we will know it was wrong

Dedupe F1 on the held-out set stays below 0.85 with hybrid matching, or latency exceeds the p95 target at the demo volume.
