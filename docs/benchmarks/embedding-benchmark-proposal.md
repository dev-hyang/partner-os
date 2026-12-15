# Proposal: choosing the embedding model (ADR-0008 §4)

| | |
|---|---|
| Status | Run 2026-12-15: MiniLM chosen (holdout F1 0.750); the 0.85 gate is not reached yet, see Results |
| Raised | 2026-12-14 by build session S1 (week 2) |
| Decides | Which of the two ADR-0008 candidates runs in-process, and its starting thresholds |
| Effort | about 3 h of build-session time once the folder is approved |

ADR-0008 (Accepted 2026-12-14) fixes the kind of model: small, local, multilingual, in-process through ONNX Runtime, behind `IEmbeddingGenerator`. Two candidates are named: `multilingual-e5-small` and `paraphrase-multilingual-MiniLM-L12-v2`. Both have 384 dimensions. This proposal covers how to pick one of the two. It does not reopen hosted APIs; they are out because of ADR-0011.

## Where things stand (week 2)

- Embeddings are stored in `intake.signal_embeddings` as `vector(384)` with an HNSW index (`vector_cosine_ops`), together with the model id. A scan gets its shortlist from pgvector, and the eval runner gets it from memory. Both score the shortlist with the same `SimilarityMatcher`.
- The generator in use is a deterministic fake, `fake-hashing-v1`. It hashes words and word pairs into 384 dimensions, needs no download, and gives CI the same numbers on every run. No provider package and no paid API are referenced.
- Fake baseline on the golden set (all 60): the best pairwise dedupe F1 is **0.58**, at threshold 0.25 (7 of 12 same-group pairs found, 5 wrong); at the default threshold of 0.6 it is **0**. The fake only sees words the two texts share, so it cannot find paraphrases or the cross-language group G8. Any real model has to beat this floor. Pairwise accuracy is no use as a gate; see CR-007.

## Protocol

1. Add `OnnxEmbeddingGenerator` (Microsoft.ML.OnnxRuntime plus a tokenizer) behind `IEmbeddingGenerator`. Config picks the model and its folder; nothing else in the code changes. CI keeps using the fake and downloads nothing (ADR-0008 §4).
2. For each candidate, sweep `--duplicate-threshold` from 0.50 to 0.95 in steps of 0.05 on the **dev** split, and keep the threshold with the best pairwise F1 (ADR-0007 §2).
3. Run once on **holdout** with that threshold. Record pairwise F1, B-cubed F1, whether G8 is found, p50/p95 embedding latency per signal on the laptop CPU, peak memory, and cold-start time.
4. Measure related-item recall@5 against `existing-items.json` (US-3, second AC) with the same vectors.
5. Pick the model with the higher holdout F1. If the two are within 0.02, pick the faster one. Record the choice and its F1 in STATUS.md, as ADR-0008's follow-up asks.

Note the e5 convention: `multilingual-e5-small` expects a `query: ` or `passage: ` prefix on its input. Both sides are signals here, so both get `query: `. The MiniLM model takes no prefix.

## Approvals and the download

The requirements session approved the folder `%USERPROFILE%\.partner-os\models\<model>` and the Microsoft.ML.OnnxRuntime package on 2026-12-14. These are the files to download, with sizes checked on 2026-12-14 against the Hugging Face file listing:

| Model (Hugging Face repository) | Files | Size |
|---|---|---|
| `intfloat/multilingual-e5-small` | `onnx/model.onnx`, `onnx/sentencepiece.bpe.model`, `onnx/tokenizer_config.json`, `onnx/config.json` | 470.3 MB + 5.1 MB |
| `sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2` | `onnx/model.onnx`, `sentencepiece.bpe.model`, `tokenizer_config.json`, `config.json` | 470.3 MB + 5.1 MB |

That is about 951 MB for both. My earlier "about 120 MB for e5-small" was wrong: 118 MB is the size of the int8-quantized variant. The benchmark uses the FP32 `model.onnx`. An int8 variant can be measured afterwards as a speed option.

The build session downloads the files only after you confirm the download in the session itself. The `OnnxEmbeddingGenerator` is written once the files are there, so it can be run against them.

## Results (2026-12-15)

`OnnxEmbeddingGenerator` (Microsoft.ML.OnnxRuntime 1.32.0 on the CPU, Microsoft.ML.Tokenizers 3.0.0 for the XLM-R SentencePiece vocabulary, mean pooling over real tokens, L2-normalized) runs both candidates. A test checks the tokenizer against the known XLM-R ids for "Hello world" (0, 35378, 8999, 2). The model comes from the catalog's `embedding` role (ADR-0016 §5) or `--embedding-model`. Matcher-only runs use the fake classifier, which copies the matcher's duplicate suggestion, so they measure the embedding model and the threshold alone.

Pairwise dedupe F1 (TP / FP / FN on the "all" split; 12 same-group pairs exist):

| Model | Threshold (best on dev) | Dev F1 | **Holdout F1** | All F1 | All TP / FP / FN | G8 (cross-language) |
|---|---|---|---|---|---|---|
| `fake-hashing-v1` (floor) | 0.25 | 0.667 | 0.286 | 0.500 | 5 / 3 / 7 | missed |
| `paraphrase-multilingual-MiniLM-L12-v2` | 0.60 | 0.706 | **0.750** | 0.600 | 9 / 9 / 3 | missed |
| `multilingual-e5-small` (`query: ` prefix) | 0.92 | 0.833 | **0.333** | 0.600 | 6 / 2 / 6 | missed |
| MiniLM at 0.55 + `qwen3.8-27b` as the duplicate judge (ADR-0008 §2) | 0.55 | 0.615 | 0.571 | 0.600 | 6 / 2 / 6 | missed |

What the sweep shows:
- **e5 is fragile here.** Its cosine scores sit in a narrow high band (unrelated text about 0.78, a paraphrase 0.94), so every threshold from 0.50 to 0.85 links almost everything (891 wrong pairs) and its best dev threshold, 0.92, does not carry over to holdout. MiniLM spreads scores widely (unrelated about 0.02, paraphrase 0.79) and holds up on holdout.
- **Choice: `paraphrase-multilingual-MiniLM-L12-v2` at duplicate threshold 0.60**, by the protocol's rule (higher holdout F1: 0.750 vs 0.333). 0.60 is already the default `Intake:Matching:DuplicateThreshold`.
- **Neither reaches the CR-007 bar of 0.85**, and the LLM judge does not close the gap: it removes most wrong links but also drops true ones.
- Missed pairs (MiniLM, 0.60): G5 (email ↔ chat), G8 (English email ↔ Chinese chat) and G6 (a tracker item ↔ the merge request that names it). G6 is exactly what ADR-0008 §3 (deterministic links on explicit references) is for; that part and the hybrid full-text search (§2) are not built yet. Most wrong links join a merge request to the ticket it implements, which is "related", not a duplicate.
- Cost and speed: about 2 s more per eval run than the fake (model load plus 51 signals) on the laptop CPU, about 470 MB of weights per model. p50/p95 per signal, peak memory and related-item recall@5 are not measured yet.

Next step and the decision it needs are in STATUS.md: build ADR-0008 §2–3 before the gate is enforced, then re-run this table.

## Not in scope

The classifier model (PRD §5.2 step 4) is a separate decision, with its own cost line (PRD §4: ≤ $0.01 per signal) and the ADR-0011 provider rule for the work instance. Once a classifier adapter exists, it can be measured with the same eval protocol.
