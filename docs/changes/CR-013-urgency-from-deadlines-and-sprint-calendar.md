# CR-013: Urgency from deadlines, impact and the sprint calendar

| | |
|---|---|
| Status | Accepted (rules); the calendar values and thresholds are set after the pilot samples |
| Raised | 2026-12-24 by the requirements session, from the lead's urgency principles |
| Decided | 2026-12-24, lead |
| Slice | S1 |

## Why

Urgency accuracy is 0.44 on the golden set. The model mostly rates `normal` items as `high`. Tuning the prompt on dev did not hold on hold-out (week 4).

The lead's principles show why the prompt alone cannot get it right: half of them depend on **the date and the team's calendar, not on the message**.

- A deadline that falls today is urgent.
- A request during sprint planning is normal.
- The same request during the sprint-end QA window is urgent.
- Anything for a patch release is urgent.

The model sees one message. It does not know today's sprint phase, and it is weak at turning "by EOD Friday" into a date. Urgency also changes over time: an item due tomorrow becomes urgent tomorrow without any new message.

## Change

**1. Urgency levels**

| Level | Meaning |
|---|---|
| `critical` | Production impact: outage, data loss, a security issue, or a customer or release blocked now. Not decided by tone alone. |
| `high` | Due today or overdue. Or tied to a patch release. Or arriving during the sprint-end QA window and about the current release. |
| `normal` | Due within the current sprint, or no time signal. Includes requests during sprint planning. |
| `low` | FYI, someday, or no action expected from me. |

**2. Split the work between the model and code**

| Who | Decides |
|---|---|
| Model | **Facts from the text:** the deadline phrase as written ("EOD", "by Friday", "before the 1.4 release"); impact flags (production, customer blocked, security, data loss); whether it concerns a patch release or the current release; and a text-only urgency. |
| Code | **The date math:** it resolves the deadline phrase against the message's sent time and the lead's time zone into a stored `dueAt`. It then computes urgency as the highest of: the model's impact level, the deadline level from `dueAt`, and the calendar level from today's sprint phase. |

Each candidate shows **why** it got its urgency, for example "due today 17:00", "QA window, release 1.4" or "production impact (model)".

**3. Sprint calendar setting**, in the General tab, editable by a Maintainer:
- sprint length and start date;
- planning days;
- QA or code-freeze days;
- release dates;
- patch releases added by hand.

The calendar is versioned and audited like the other settings (ADR-0020).

**4. Daily re-evaluation without a model call.** A daily pass recomputes urgency for open candidates from `dueAt` and the calendar. A change is recorded as a system event, so the queue reflects "due today" on the day it becomes true.

**5. Guards**
- Tone alone ("URGENT!!!", red flags) raises urgency by at most one level and never to `critical`. The ADR-0006 rules for injected urgency still apply.
- A message older than 7 days with no `dueAt` does not stay `high` on its own.

**6. Learn from real samples first**, as the lead asked:
- During the pilot (CR-012), urgency is advisory and the lead corrects it in the queue.
- After about 40 to 60 corrections that cover every level, the requirements session reviews them with the lead and fixes the calendar values and any thresholds.
- Real samples and corrections stay in a **work-only local eval split**, never in the repository (ADR-0005). The synthetic golden set gets new hand-written cases from the patterns found, so CI covers them too:
  - deadline today;
  - the QA window;
  - a patch release;
  - planning week;
  - an old message with no deadline;
  - a shouted but trivial request.

## Questions for the lead (answer any time before the review)

1. Sprint length, and which weekday it starts.
2. Planning days, and the QA or code-freeze window (for example, the last 2 working days).
3. How patch releases are announced: a Jira fix version, a GitLab tag or milestone, or a chat message. Code could then detect them.
4. Is "due today" `high`, or `critical` when it comes from a customer?
5. Who counts as a priority person (manager, account owner)? A priority person's request goes up one level.

## Impact

| Area | Impact |
|---|---|
| PRD sections | S1 §5.2 step 4 (the classifier returns deadline and impact facts); §5.6 General tab (sprint calendar); a new urgency-reason field on the Candidate. Updated when built. |
| ADRs | a new ADR from the build session for `dueAt`, the calendar and the daily pass; ADR-0015's output schema gains fields |
| Code | prompt version `s1-classify-v6` with new output fields; deadline resolver; calendar setting; daily pass; urgency reason in the UI |
| Eval | an urgency gate stays report-only until the review; urgency metrics split by the reason that decided them |
| Schedule | built during the pilot's sample-collection weeks, after the first two real sources |

## Decision

Accepted by the lead on 2026-12-24. Their principles, verbatim: "Usually if there is dedicated deadline/timeline to submit within today, it should be urgent. within sprint planning time window, we can consider it normal; during sprint end (QA time window), consider urgent; patch release consider urgent". The split between model and code and the guards are the requirements session's recommendation, accepted with this CR.

## Implementation

Build session S1:
1. During the pilot: urgency marked advisory, and corrections recorded (CR-012).
2. In parallel: the deadline and impact fields (`s1-classify-v6`), the deadline resolver, the calendar setting, the daily pass, and the reason shown in the UI, with synthetic golden cases for each rule. v6 must pass every existing gate, including dedupe on hold-out.
3. After the review: the calendar values and thresholds are fixed, and the urgency gate is enforced.
