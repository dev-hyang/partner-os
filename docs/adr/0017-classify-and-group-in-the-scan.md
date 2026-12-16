# ADR-0017: Classify and group in the scan: ids through Scheduling, text through an Intake read contract

- Status: Accepted (2026-12-16, requirements session)
- Date: 2026-12-16
- Deciders: Tech Lead (requirements session accepts)
- Related: PRD S1 §5.2 steps 4–6, §5.4, §7, §8 (cost); US-1, US-2, US-3, US-8; ADR-0002, ADR-0008, ADR-0009 §6, ADR-0013, ADR-0014, ADR-0015

## Context

- The classifier (ADR-0015) and the duplicate judge (prompt `s1-classify-v2`) run in the eval only. A scan stops after embed and match, so nothing reaches a `Candidate`.
- Intake owns the signal text (ADR-0014). Triage owns `Classification`, `Candidate` and `Relation` (PRD §7). Scheduling drives a run and writes the run log, which must never contain a message body (ADR-0009 §6).
- The run log needs, per source, the signals sent to classification, `needs_human`, tokens and cost, and step events for `classify`, `validate` and `group` (PRD §5.4, US-8).
- When the daily token budget is reached, classification pauses and signals wait as `pending` (PRD §8). A failing model call must not lose a signal.
- The matcher's candidates exist only in memory during the scan today, so a later step cannot see what the classifier should judge.

## Decision

Classify and group **synchronously inside the run**, right after each source's Intake scan, with only ids crossing Scheduling.

1. **Intake stores its match proposals** (`intake.signal_matches`: signal, matched signal, score, kind, evidence) in the scan's transaction, and `SourceScanResult` carries the ids of the new kept signals.
2. **Intake exposes a read contract**, `ISignalReader` in `PartnerOs.Intake.Contracts`: for given signal ids it returns the text and the stored candidates with excerpts. Text is still untrusted data (ADR-0006).
3. **A new `PartnerOs.Triage.Contracts`** with `ISignalTriage.TriageAsync(workspace, signalIds)`, returning counts only (sent, classified, needs_human, not a request, pending, budget reached, tokens, cost, candidates opened, signals linked, failures by exception type).
4. **Scheduling calls it** after a source's scan succeeds, outside the scan's retries, and writes the counts to the run log (`ScanRunSource.NeedsHuman`, run tokens and cost) and as `classify` and `group` step events. Scheduling never sees text. If Triage itself throws (for example the database), the source fails with the redacted error.
5. **Triage records every signal as `pending` first**, in its own transaction, then classifies one at a time and saves each result with its grouping in one transaction (model, prompt version, fields, tokens, cost). Each call also picks up older `pending` signals of the workspace, oldest first, at most `Triage:MaxPerCall`. A model call that still fails after the client's own retries leaves the signal `pending` with the exception type and ends this call, so a provider outage costs one failed call per run, not one per signal; the source still succeeds. After `Triage:MaxAttempts` failed calls the signal goes to the queue as `needs_human` (`error:<type>`).
6. **Budget:** before each call, Triage compares the workspace's tokens since 00:00 UTC with `Triage:DailyTokenBudget` (0 = no limit). At or over it, the rest stay `pending`, the result says so, and the run log shows a warning.
7. **Group:** a classified signal whose `duplicate_of` names a signal that already belongs to a Candidate is linked to it. If that signal is in no Candidate yet (still pending, or judged not a request), both open one Candidate, so the need is never shown twice. Any other request opens its own Candidate; a signal judged not a request opens none. The `duplicate_of` target, `related` ids and dependency hints become `Relation` rows (kind `duplicate`, `related`, `upstream`, `downstream`, with score and evidence), one per Candidate, kind and target. A `needs_human` signal opens its own Candidate with `needsHuman` set and no urgency (US-2). That includes a valid answer that US-2 calls unsure (CR-008): a request with too little to triage (`insufficient_info`) or a confidence below the model's threshold (`low_confidence`, prompt `s1-classify-v3`). Its fields are stored for the reviewer, but it sets no urgency and links to nothing. A Candidate takes the type of its first classified signal and the highest urgency of its signals; it needs a human only while none of its signals is classified.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Ids through Scheduling, text through an Intake read contract (chosen) | Run log gets counts in the same run; Scheduling stays body-free; no new infrastructure | Two contract calls per source; Triage depends on an Intake contract |
| Integration event per signal, Triage consumes it through the outbox | Decoupled; at-least-once by design | Classification happens after the run ends, so the run cannot report tokens, cost or `needs_human`; a second event back to Scheduling is needed |
| Intake calls Triage directly with the text | One call | Intake would depend on Triage; text and classification concerns mix in one module |
| Pass text through Scheduling's run | Simple wiring | Breaks ADR-0009 §6: the run executor would hold message bodies |

## Consequences

- Positive: a scan now ends in Candidates with linked signals (US-1); the run log shows classification counts, tokens and cost (US-8); the budget and failures never lose a signal.
- Negative / accepted costs: a run takes longer by the classify calls (about 1 s per signal with the gateway model); the day boundary is UTC until the General tab's time zone exists (week 4); a source's classify counts include older pending signals of other sources that the same call picked up; two Candidates that turn out to be one need are not merged automatically (the review UI's Merge does that).
- Required follow-up (from the acceptance review): Scheduling locks per source, so two overlapping runs of different sources would read the same pending backlog and classify, group and count it twice. A triage pass must claim its rows. Done with the ADR's acceptance: the pass holds a per-workspace Postgres advisory lock (`PostgresTriageLock`); a second run waits, then triages what is still pending. An integration test runs two passes over one backlog and expects each signal classified once.
- Follow-ups: a signal whose Triage call failed before its `pending` row was saved is not re-sent (the source fails and shows in the run log); the review queue UI reads Candidates and Relations.

## How we will know it was wrong

A run regularly exceeds the scan interval because of classify calls (then move classify to the outbox and report it in a separate run step), or the run log and the queue disagree on counts.
