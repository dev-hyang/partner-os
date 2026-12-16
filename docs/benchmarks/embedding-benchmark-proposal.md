# Proposal: choosing the embedding model (ADR-0008 §4)

| | |
|---|---|
| Status | MiniLM chosen (holdout F1 0.750 alone); ADR-0008 §3 built, §2 measured and not built; with the classifier as duplicate judge (prompt v2) holdout F1 is 0.889, above the 0.85 gate, see "Duplicate judge" |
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
- Missed pairs (MiniLM, 0.60): G5 (email ↔ chat), G8 (English email ↔ Chinese chat) and G6 (a tracker item ↔ a merge request about the same field). Correction: G6 shares no explicit reference (the MR names CORE-201, the ticket is INT-112), so ADR-0008 §3 cannot link it; see the next section. Most wrong links join a merge request to the ticket it implements, which is "related", not a duplicate.
- Cost and speed: about 2 s more per eval run than the fake (model load plus 51 signals) on the laptop CPU, about 470 MB of weights per model. p50/p95 per signal, peak memory and related-item recall@5 are not measured yet.

## ADR-0008 §2–3 (2026-12-15, later the same day)

**§3, deterministic links (built).** `SignalReferences` reads what a signal belongs to (its mail or chat thread, tracker issue key, or merge request) and the keys its text names (`INT-102`, `BILL-301`, `!482` in the same project). Two rules, with the reason stored as evidence:
- Same thread, issue or merge request → **duplicate**, whatever the similarity.
- One signal names the other's own key → **related**, and similarity cannot turn it into a duplicate: an item that cites another by key is about that item, not a second copy of it (for example a merge request asking about BILL-301, or a ticket saying "different from INT-102"). Both naming the same third key (an invoice number) only adds the candidate.

Reference links always reach the candidate list, ahead of the similarity top-K. The scan finds stored signals by reference through two GIN-indexed `text[]` columns (migration `SignalReferences`).

| Model, threshold | Dev F1 | Holdout F1 | All F1 | All TP / FP / FN |
|---|---|---|---|---|
| MiniLM 0.60, before §3 | 0.706 | 0.750 | 0.600 | 9 / 9 / 3 |
| MiniLM 0.60, with §3 | 0.706 | 0.750 | **0.643** | 9 / 7 / 3 |
| e5-small 0.92, with §3 | 0.833 | 0.333 | 0.667 | 6 / 0 / 6 |

The one fixed link (m12 → t09, 2 wrong pairs) spans the two splits, so only "all" moves. No golden pair shares a thread, issue or merge request.

**§2, hybrid full-text + RRF (measured, not built).** A prototype over the stored MiniLM vectors gave two findings:
1. **Ranking is already solved.** For every duplicate pair the earlier partner is the **first** cosine candidate (10 of 10). Equal-weight RRF with a lexical ranking keeps 8 first and 1 second, and pushes G8 (English ↔ Chinese, no shared words) to **17th**, out of the top 5 the classifier sees. Hybrid matching as written would lower candidate recall here.
2. **The gap is the decision, not the ranking.** The missed pairs score 0.54 (G5), 0.56 (G8), 0.59 (G6); the remaining wrong links score 0.62–0.77 (MR ↔ the ticket it implements, two different incidents at the same carrier, two notes on `label.created`). No cosine threshold separates them, and lexical overlap does not either (wrong pairs share as many identifiers as true ones). Only a judge that reads both texts can.

So §2 needs a decision before it is built (STATUS.md): build it as a lexical channel that only adds candidates, never re-ranks or removes semantic ones, or defer it until a golden case needs it. The way to close the F1 gap is the classifier's duplicate decision over the top candidates: the first `qwen3.8-27b` judge run lost true pairs, so the next step is a better judge prompt measured on the same protocol.

## Duplicate judge (2026-12-16, prompt `s1-classify-v2`)

ADR-0008 §2 leaves the final duplicate or related decision to the classifier. The first judge run (prompt v1) lost true pairs, and the cause was the input, not the model: each candidate was sent as its **title only**, and a chat message's title is its channel (`#platform`) while a merge request's is `project!iid`. Four of the six missed pairs had a chat candidate.

Prompt v2 changes:
- Each candidate carries its source, an excerpt of its text (at most 400 characters, untrusted data like the signal) and the reference evidence (§3).
- The system prompt says how to tell a duplicate from a related item, in general terms: compare the need, not the wording, channel or language; a ticket that tracks a reported problem is a duplicate; a merge request note about the code change itself is related to its ticket; judge by the ask, not by the kind of item. No golden-set text is in the prompt.
- Temperature 0 for the OpenAI-compatible model (catalog field `Temperature`). At the gateway's default temperature the same prompt gave all-split F1 0.762, 0.857 and 0.909 in three runs.

Tuning used dev errors only: one rule was reworded after v2's first run missed G6 on dev (a merge request note passing on a merchant's ask). Holdout errors did not change the prompt.

Results, `qwen3.8-27b` judging the MiniLM candidates (0.60), all 60 signals:

| Setup | Runs | Dev F1 | **Holdout F1** | All F1 | All TP / FP / FN |
|---|---|---|---|---|---|
| MiniLM alone (fake classifier copies the matcher) | 1 | 0.706 | 0.750 | 0.643 | 9 / 7 / 3 |
| Judge, prompt v1 (titles only) | 1 | 0.615 | 0.571 | 0.600 | 6 / 2 / 6 |
| Judge, prompt v2, temperature 0 | 8 of 9 | 0.923 | **0.889** | 0.909 | 10 / 0 / 2 |
| Judge, prompt v2, temperature 0 | 1 of 9 | 0.923 | 0.800 | 0.870 | 10 / 1 / 2 |

- The gateway is not bit-for-bit deterministic at temperature 0: one run in nine linked t08 to e08 (a ticket comment saying a second merchant also needs bulk label creation; gold: not a duplicate). That pair is the borderline case of the set.
- Still missed: G6 (dev; the merge request note relays the ask but is mostly an FYI about CORE-201) and G5 (holdout; a heads-up about a certificate rotation and a question whether anything must change).
- Without the `matcher` hint field the result is the same, so the hint does not anchor the judge.
- The other classifier metrics did not regress (details in `classifier-model-comparison.md`).
- The dedupe gate is now enforced when both models are real (CR-007). CI runs both fakes, so it stays reported there.

## Not in scope

The classifier model (PRD §5.2 step 4) is a separate decision, with its own cost line (PRD §4: ≤ $0.01 per signal) and the ADR-0011 provider rule for the work instance. Once a classifier adapter exists, it can be measured with the same eval protocol.
