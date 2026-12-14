# PRD — S4 Team Cadence & Reports (Daily standup, Weekly / Project view, Release Review)

| | |
|---|---|
| Status | Draft v0.1 (2026-12-14) |
| Owner | Tech Lead (author) |
| Phases | **S4a** Daily standup + Weekly report + Project view · **S4b** Release Review |
| Recommended order | S1 → **S4a** → S2 → S3 → **S4b** (see §11) |
| Related | ADR-0003, ADR-0006, ADR-0009, ADR-0010, ADR-0011, **ADR-0012** (facts + grounded narrative), PRD S1 |

## 1. Problem

- **Daily standup:** each person spends a few minutes before the meeting reconstructing "what did I do yesterday" from tickets, MRs and chat. In the meeting, status recitals crowd out the only part that needs everyone: blockers and handoffs. Blockers raised verbally are often not written down, so nobody owns the next step and they come back the next day.
- **Weekly / project status:** progress, blockers, dependencies, budget and staffing are spread over the tracker, MRs, chat and spreadsheets. Status reports get assembled by hand, late, and mostly look backward.
- **After a release:** the retrospective depends on memory. Facts that exist (how long MRs waited, which blockers aged, what alerts fired after the deploy, what scope was added mid-sprint) are not in the room, so the discussion drifts to opinion and the same problems repeat.

## 2. Goal, principles, non-goals

**Goal.** Reports that help the team **take ownership and move faster**. They are produced from data the team already creates, cost each person under 2 minutes a day, and every blocker leaves the meeting with a named next step.

**Principles (Requirements, apply to every report)**

| # | Principle | What it means in the product |
|---|---|---|
| P1 | **Clear at a glance** | Fixed sections in a fixed order: Progress → Blockers & asks → Dependencies → Risks → Next. Each item fits one line, with a status chip, an age and an evidence link |
| P2 | **Ownership, not blame** | A blocker is written as *what is blocked → impact → the ask → next-action owner → by when*. It never says who caused it. Wording is about the work ("MR !482 has waited 2 days for review"), not the person ("Sam hasn't reviewed") |
| P3 | **No individual productivity scoring** | No per-person counts of commits, tickets, hours or "velocity", and no rankings between people. Flow metrics are team-level only. The resource view shows *planned allocation*, not output |
| P4 | **You see it first** | Each person sees and can edit their own standup entry before it is shared. Nothing about a person is published without that chance; an entry nobody reviewed is marked "auto-draft" |
| P5 | **Facts are computed, not generated** | Numbers, dates, statuses and health colors come from data and rules. The model only writes sentences that cite those facts (ADR-0012). Every item links to its evidence |
| P6 | **Asks are tracked until done** | A blocker or action item carries over day to day until it is resolved. Aging makes it *more visible* (it moves up, then into the weekly "help needed"), never more accusatory |
| P7 | **Credit the unblock** | Resolved blockers and the people who helped are shown ("Unblocked by …"). Good news is part of the report |

**Non-goals**

- Performance reviews or HR use. The UI and the policy state that report data must not be used to evaluate individuals.
- Time tracking or timesheets.
- Replacing the issue tracker. Partner OS reads it; it is not a second backlog.
- Recording or transcribing meetings by default (optional, §5.1).

## 3. Users

| User | Needs |
|---|---|
| Team member | A pre-filled standup entry to confirm in under a minute; a clear place to say "I need X from Y" |
| Tech lead / Scrum master (primary) | One screen to run the standup; blockers with owners; a weekly status that writes itself; a release review that starts from facts |
| Project stakeholder / manager | A project page that answers "on track? what's blocked? what do you need from me?" without a meeting |

## 4. Success metrics

| Metric | Baseline | Target |
|---|---|---|
| Time each person spends preparing for standup | measured in week 1 (self-reported) | ≤ 2 min |
| Standup length (team of 5–8) | measured | −30% |
| Blockers that leave the standup with a next-action owner and a date | not tracked | ≥ 95% |
| Median blocker age (open → resolved) | measured in first 2 weeks | −30% after 6 weeks |
| Time to produce the weekly report | measured | ≤ 10 min (review and publish only) |
| Factual errors in published narrative (numbers or statuses not matching data) | — | 0 in the eval set; < 1 per 20 reports in use |
| Team survey: "reports help us move faster" and "reports do not feel like blame" | — | both ≥ 4 / 5 |

## 5. Scope

### 5.1 Daily standup (S4a)

**Flow**

| When | What happens |
|---|---|
| Standup time − 30 min (per Schedules, ADR-0009) | Collect activity since the last standup (§6). Generate one **draft entry per person** and the **team header**. Detect blockers with rules (§5.4) |
| −30 → 0 min | Each person gets a link to their own draft: confirm, edit, add a note or an ask. About 1 minute. Optional |
| Meeting | The facilitator view shows the team header, then **blockers first** (oldest first), then people in a fixed rotation. Each person: 3 lines. Discussion is about blockers and handoffs; status was already read |
| After meeting | The facilitator records decisions and assigns next-action owners to new blockers (one click each). Optionally paste notes or a meeting transcript to extract decisions and action items (work instance only, with team consent). **Publish**: copy as Markdown or post to the team chat (post goes through the gateway as an L1 action with approval, S2) |

**Entry format (per person)**

```
Alex Chen                                                       ✔ reviewed
  Done      ✔ INT-112 webhook retry backoff merged (!491)      → INT-114 contract tests 60%
  Today     INT-114 finish contract tests · review !495
  Needs     ⛔ Staging creds for carrier sandbox → ask: Platform (Riley) · by Wed      age 1d
```

**Team header**

```
Sprint 14 · day 6 of 10 · Sprint goal: "Merchants can subscribe to shipment webhooks"   ◐ at risk
  Since yesterday: 4 done · 2 new blockers · 1 unblocked (thanks Riley)
  Risks to goal: INT-114 depends on PLAT-403 (due Thu, not started)
```

**View:** list only (P1). A small sprint burn-up chart is **optional**, off by default.

### 5.2 Weekly report and project view (S4a)

**Project** is a first-class entity: name, goal, owner, members with planned allocation %, scope mapping (tracker epics, labels or fix versions), milestones (date + scope), dependencies, budget lines, risks.

**Project health** is computed by rules (never by the model) on five dimensions, each with a reason shown next to the color. An owner may override a color with a written note; the override is shown and audited.

| Dimension | Green | Amber | Red |
|---|---|---|---|
| Schedule | Forecast date (from recent throughput) ≤ milestone date | Forecast ≤ milestone + 5 working days | Later |
| Scope | Added scope ≤ 10% since baseline | ≤ 25% | > 25% |
| Blockers | None older than 2 working days | Any 3–5 days | Any > 5 days, or blocking a milestone item |
| Dependencies | All needed-by dates covered | One at risk | One late on the critical path |
| Budget | Burn ≤ plan | ≤ plan + 10% | More |

**Weekly report (per project, then a portfolio roll-up)** in fixed order:

1. **Headline**: health chips + one sentence each; what changed since last week.
2. **Progress**: milestones with % done and forecast; done this week (linked).
3. **Blockers & asks**: open items with age, impact, ask, next-action owner, due. Items older than 3 days are in a **"Help needed"** box at the top.
4. **Dependencies**: table *we need → from team/service → contract → needed by → status*, plus *others need from us*.
5. **Risks**: likelihood, impact, mitigation, owner.
6. **Budget & resources**: planned vs actual (money or hours, entered or imported) and model cost (automatic). Allocation by project per person as **planned %**, with over-allocation flags (> 100%) as a planning issue, not a person issue.
7. **Decisions needed**: what, from whom, by when.
8. **Next week focus**: 3 bullets.

**Views (Requirement: full overview on one page)**

| View | Contents |
|---|---|
| Portfolio | One card per project: 5 health chips, milestone forecast, open blockers count with the oldest age, "help needed" count |
| Project detail | Milestone timeline (planned vs forecast) · burn-up (scope line + done line, so scope change is visible) · blocker list with age bars · dependency graph (our services and the other teams', colored by status) · budget burn line vs plan · allocation table |
| Report | The weekly report above, printable, with the same charts; published reports are immutable snapshots with a version |

### 5.3 Release Review (S4b): fact-based retrospective

**Trigger:** a release (fix version or deploy tag) reaches production, plus an observation window (default 3 working days). It can also be started manually.

**Inputs:** daily summaries and weekly reports in the release window; tickets (planned vs added vs dropped scope, carryover); MRs (lead time, review wait, rework); deploy events, rollbacks, hotfixes (S2); post-release alerts, incidents and error-log trends (S3); blocker history; action items from the previous review.

**Report sections**

1. **Release facts**: planned vs actual dates; scope planned / added / dropped; lead time for changes, deployment frequency, change failure rate, time to restore (DORA four keys for this release); escaped defects and post-release alerts vs the previous release.
2. **Timeline**: key events from kickoff to observation end (scope changes, blockers opened and resolved, deploys, alerts, incidents).
3. **What helped / what hurt**: 3–5 **patterns, each with evidence**, e.g. "4 of 6 blockers were waiting for review for more than 2 days"; "alerts for `carrier-gateway` doubled in the 24 h after deploy, all from one endpoint".
4. **Last review's actions**: done or not, and whether the target measure moved.
5. **Proposed actions** (max 3): each has a volunteer owner, a due date and a success measure. On acceptance, each becomes a ticket or queue item, and open actions show in daily standups until done (P6).

**Format:** blameless postmortem style. Systems and processes are the subject; people appear only as owners of actions and as helpers (P7).

**Replacing vs supporting the retro.** By default the report is pre-read for a short meeting. A team may choose **async mode**: members comment and vote on patterns and actions for 2 days, then a 15-minute call settles the top actions, which can replace the classic retro. Either way, the team decides, not the tool.

**Views (Requirement):** one page with: release timeline · scope chart (planned / added / dropped) · lead-time distribution · alert volume before vs after release · blocker aging · action follow-up table.

### 5.4 Blocker detection (deterministic rules, configurable in Settings → Classification)

| Rule | Default threshold |
|---|---|
| Ticket stays in the same in-progress status | > 3 working days |
| Ticket flagged, labeled `blocked`, or moved to a blocked status | immediately |
| MR waiting for first review | > 1 working day |
| MR with failing CI | > 1 working day |
| Linked dependency in another team not done, needed by an item due within 5 days | immediately |
| Question from the S1 queue unanswered | > 1 working day |
| A person writes an ask in their standup note | immediately |

A detected blocker is a **suggestion** until someone confirms it or it is dismissed ("not a blocker" is a correction that feeds evaluation).

### 5.5 Out of scope for S4

- Per-person dashboards or metrics (P3).
- Automatic posting without approval.
- Joining meetings as a bot or recording audio.
- Portfolio finance beyond simple budget lines.

## 6. Sources (in addition to S1)

| Source | Used for | Phase |
|---|---|---|
| Tracker: status changes, assignee, sprint, links, fix version | Done / in progress / blocked, dependencies, scope change | S4a |
| Code review: MRs opened, merged, reviewed, CI status | Done / in progress, review waits | S4a |
| S1 queue: accepted items, open questions | Asks and new work | S4a |
| Calendar: out-of-office only | Show "away", do not ask for an entry | S4a |
| Standup notes / pasted transcript (optional, consent) | Decisions, action items | S4a |
| Deploys, rollbacks (S2); alerts, incidents, error trends (S3) | Release Review | S4b |

All adapters follow ADR-0004. In the demo instance they read synthetic fixtures (§10).

## 7. User stories and acceptance criteria

**US-1: Pre-filled standup entry**
- *Given* yesterday Alex merged !491 linked to INT-112 and moved INT-114 to In Progress, *when* drafts are generated, *then* Alex's entry lists INT-112 under Done (link to !491) and INT-114 under Today, and every line links to its evidence.
- *Given* Alex edits the entry, *then* the edit is kept, the entry is marked "reviewed", and regeneration never overwrites it.

**US-2: Blockers leave with an owner**
- *Given* the MR-review rule detects !495 waiting 2 days, *then* it appears at the top of the facilitator view as a suggested blocker with the ask "review !495".
- *When* the facilitator confirms it and assigns Riley with a due date, *then* it shows in tomorrow's standup with its age until resolved, and when it is resolved it shows "Unblocked by Riley".

**US-3: Weekly report writes itself**
- *Given* a project with milestones and mapped epics, *when* the weekly report is generated, *then* all 8 sections are filled, each health color shows its rule reason, and every number in the narrative matches a computed fact (ADR-0012 validator).

**US-4: Help needed is visible**
- *Given* a blocker older than 3 working days, *then* it appears in the weekly "Help needed" box with the ask and the next-action owner, and in the portfolio card's count.

**US-5: Release Review from facts**
- *Given* release `2027.02` deployed and the observation window ended, *then* a draft review is generated with the release facts, a timeline, at least 3 patterns each citing evidence, and the status of last review's actions.
- *When* the team accepts a proposed action, *then* a ticket or queue item is created (through the gateway, with approval in S2) and the action shows in daily standups until done.

**US-6: No blame, no scoring**
- *Given* any generated report, *then* it contains no per-person counts or rankings, and no sentence with a person as the subject of a negative status. The tone eval set (§10) passes 100%.

## 8. Data model (first cut)

| Entity | Key fields |
|---|---|
| `TeamMember` | memberId, displayName, external identities (tracker, code review, chat), standup rotation order |
| `Sprint` | id, name, goal, start, end, source ref |
| `WorkItemEvent` | itemKey, kind (status, assignee, link, sprint, version), from, to, at, actor |
| `Project` | id, name, goal, ownerId, scopeQuery, baselineAt |
| `Milestone` | projectId, name, dueAt, scopeQuery, baselineSize |
| `Allocation` | projectId, memberId, plannedPct, from, to |
| `BudgetLine` | projectId, category, plan, actual, unit (money or hours), source (manual, import, model-cost) |
| `Dependency` | projectId, needItemKey, fromTeam or service, contract, neededBy, status |
| `Blocker` | id, itemKey, detectedBy (rule or person), ask, impact, nextOwnerId, dueAt, state (suggested, open, resolved, dismissed), resolvedBy, evidence[] |
| `StandupEntry` | date, memberId, done[], today[], needs[], note, reviewed, version |
| `Report` | id, kind (daily, weekly, release), scope (team or project or release), period, version, state (draft, published), factSetId, narrative, publishedBy |
| `FactSet` | id, computedAt, settingsVersion, facts[] with id, type, value, evidence (ADR-0012) |
| `ActionItem` | id, sourceReportId, title, ownerId, dueAt, successMeasure, state, ticketKey |

## 9. Non-functional requirements

- **Privacy:** per-person activity is visible to the team only (role ≥ Viewer of that workspace). No export of per-person histories. Retention follows Settings → General. In the work instance, start only after the team agrees, and confirm with the manager or HR that activity summaries are allowed (they can be read as employee monitoring).
- **Untrusted content:** source text never reaches the narrative model directly; the model sees the FactSet only (ADR-0006, ADR-0012).
- **Works without the model:** if the LLM call fails or is over budget, every report still renders from facts with template sentences.
- **Performance:** daily drafts for a team of 8 in ≤ 60 s; weekly report ≤ 2 min.
- **Accessibility:** status chips carry an icon and a label, not color alone; charts have a table view; keyboard-only facilitator view.

## 10. Evaluation (ADR-0007 extended)

- **Synthetic dataset:** two Fabrikam sprints (10 working days each) with 6 team members, a release, scope added mid-sprint, 8 blockers (including 2 false positives), 3 cross-team dependencies, and post-release alerts.
- **Gold labels:** expected done / today per person per day, expected blockers and their states, expected health colors, expected release facts and patterns.
- **Checks:** blocker detection precision ≥ 0.85 and recall ≥ 0.9; health colors 100% match the rules; narrative number-grounding 100%; **tone set** of 20 cases (e.g. a long-waiting review) where any blame phrasing or per-person ranking fails the case (LLM judge with a rubric, plus human spot checks).

## 11. Phasing and order

| Phase | Contents | Size |
|---|---|---|
| **S4a** | Sources (tracker events, MRs, calendar OOO), blocker rules, standup drafts and facilitator view, projects, health rules, weekly report, portfolio and project views | ~4 weeks |
| **S4b** | Release Review: release window, DORA facts, timeline, patterns, action follow-up | ~3 weeks |

**Recommended order: S1 → S4a → S2 → S3 → S4b.**
- S4a reuses S1's adapters, scheduler and settings and is used **every day**, so it gives the fastest real feedback.
- S4b needs deploy and alert data that S2 and S3 bring. Before that, a reduced Release Review can run from tracker fix versions and manually entered deploy dates.

## 12. Open questions

1. Standup format: per person (default) or "walk the board" by ticket? Proposal: support both, team setting.
2. Should drafts be visible to the whole team before the meeting or only to their owner until they confirm? Proposal: owner only until standup time.
3. Budget source: manual entry first; import from a spreadsheet later?
4. Transcripts: allow pasting only (proposal), or connect a meeting-notes source later?
