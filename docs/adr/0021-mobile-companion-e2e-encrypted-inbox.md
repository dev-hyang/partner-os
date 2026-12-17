# ADR-0021: Mobile companion: the laptop stays the engine; an end-to-end-encrypted cloud inbox per instance

- Status: Accepted (2026-12-17, requirements session). Option 3 (more than one user, sharing and assignment) is recorded and **pending until promoted**.
- Date: 2026-12-17
- Deciders: Tech Lead (requirements session)
- Related: PRD S1 §5.3, §5.7; ADR-0002, ADR-0005, ADR-0006, ADR-0010 §5, ADR-0011, ADR-0013, ADR-0018, ADR-0019 (condition 2)

## Context

- The lead wants to see and act on the review queue from a phone, at any time, in both the demo and the work instance.
- Today the host binds to 127.0.0.1 only (ADR-0019 condition 2), so a phone cannot reach it. Opening an inbound port, or relaying through a tunnel service, would expose the laptop.
- The scan reads Outlook, Teams, Jira and GitLab with the user's own credentials. Moving the scan to a cloud server would put those credentials in the cloud. The lead's rule: credentials and other secrets must never be exposed.
- The lead relaxed the work-data boundary (ADR-0011) for this feature: work content may leave the laptop **only end-to-end encrypted**, so that the cloud provider, a leaked database key or a wrong row-level security policy exposes ciphertext only.
- A comparable pattern already works in the lead's `workdesk` project: local first, an optional Supabase cloud mode with login, TOTP and row-level security, and secrets encrypted in the browser from a passphrase.
- Assumptions: one user for now; a few hundred open items; free hosting tiers are enough. Free-tier limits change and must be checked when this is built.

## Decision

**The laptop keeps doing all the work and keeps every credential. Each instance gets its own cloud project that holds an end-to-end-encrypted copy of the queue and an encrypted action inbox. A phone web app signs in, unlocks the data with a passphrase once per device, reads the queue and queues actions; the laptop applies them.**

1. **Unchanged on the laptop.** Scanning, classification, redaction, raw signals, the redaction map, all source and model credentials, and the database stay local. The host still binds to 127.0.0.1 only. The laptop only makes **outbound** calls: it pushes the encrypted copy and pulls queued actions. Nothing connects in.
2. **One cloud project per instance.** Demo and work each use their own Supabase project, their own account data and their own passphrase. Nothing is shared between them (ADR-0011 §1). In the work instance the project URL must be listed in `ApprovedEndpoints`, as for the gateway (ADR-0016). The repository holds no work project URL or key; the phone app asks for the project at setup and keeps it on the device.
3. **What is copied.** A projection of the review queue: each Candidate with its summary, type, urgency, service, confidence, `needs_human` reason, relations with evidence, and the display text of its linked signals (re-identified, so real names are readable), plus run summaries (counts, cost, errors). Before encryption:
   - every span the ADR-0018 secret rules detect becomes `[SECRET]`, so credentials never leave the laptop, not even as ciphertext;
   - source code becomes `[CODE: lang, n lines]`, as for the gateway;
   - each signal's text is capped (default 2,000 characters).
   The cloud keeps only Open and Snoozed Candidates plus anything changed in the last 30 days; the laptop deletes the rest.
4. **Encryption.**
   - The key is derived from the instance passphrase with PBKDF2-SHA-256 (at least 600,000 iterations; Argon2id if a vetted browser build is available) and a per-project salt. Each record is encrypted with AES-256-GCM and a random 96-bit nonce. The record id, owner and version are bound as associated data, so a record cannot be swapped or replayed under another id.
   - Only these columns stay plaintext: record id (a random UUID, not the internal id), owner, record kind, version, updated time and a deleted flag. Everything else is in the ciphertext, including service and customer names. Filtering and sorting happen on the phone after decryption.
   - A key-check value lets a device verify the passphrase without storing it.
5. **Keys on devices.**
   - Phone: the passphrase is entered once per device. The key is kept in IndexedDB as a **non-extractable** WebCrypto key ("remember this device"); it can be forgotten from the device menu.
   - Laptop: the key, and the sync session's refresh token, are stored with Windows DPAPI for the current user.
   - Changing the passphrase: the laptop re-encrypts and re-uploads everything, which signs out every remembered device. A forgotten passphrase loses nothing: choose a new one and re-sync, because the laptop is the source of truth.
6. **Sign-in and access.**
   - Supabase Auth with email and password, plus TOTP that is required for every read and write: row-level security checks `owner_id = auth.uid()` **and** the `aal2` assurance level. Sign-up is closed once the owner account exists.
   - The laptop syncs as that same user with its refresh token. The `service_role` key is never used, stored or configured anywhere; the environment guard refuses to start if it finds one.
   - The laptop UI keeps its local sign-in (ADR-0019 condition 2), so both the laptop and the phone require a sign-in. Joining them into one identity is a later step (ADR-0010 §5).
7. **Actions from the phone.**
   - MVP actions: Accept, Dismiss (with reason), Snooze, Reopen and Correct. Merge, Split, batch accept and schedule changes stay on the laptop.
   - An action record holds the kind, the target record id and the version it was based on in plaintext; its parameters (reason, date, corrected value) are encrypted.
   - The laptop pulls actions about once a minute while it runs, applies each through the same Triage logic as the web app (permission check, 409 on a stale version, audit with before and after state, channel `mobile`), and writes back an encrypted result: applied, or rejected with the reason. The phone shows pending, applied and rejected states.
8. **Notifications.** Web Push, sent by the laptop with VAPID keys kept in DPAPI. A notification carries counts only (for example "3 new, 1 critical"), never a title, a name or a service, so the push services see nothing sensitive. On iPhone this needs the app added to the home screen.
9. **The phone app.** A separate build entry of the existing `web/` React app (ADR-0002), hosted as static files (GitHub Pages or Cloudflare Pages). It ships its libraries locally (no CDN at runtime) and a strict Content-Security-Policy. Signal text is shown as text only, as in ADR-0019 §8. It always shows when the copy was last synced, and warns when that is more than 30 minutes ago.
10. **One owner per row, from the start.** Every cloud row carries `owner_id`, and the laptop's sync is bound to one owner. Option 3 (several users, sharing, assignment) is **not built**; this only keeps it possible.
11. **Checks in CI.**
    - Every pushed record decrypts, and its plaintext columns hold nothing outside the allowed list.
    - The seeded secrets and seeded code never appear, even in the decrypted payload.
    - Row-level security tests: another user, a session without TOTP and an anonymous session read nothing and write nothing.
    - The guard refuses a `service_role` key, demo and work pointing at the same project, and a work project that is not in `ApprovedEndpoints`.
12. **Order of work.** After S1. Demo first, end to end; then the work instance, using the same code with its own project and passphrase.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Laptop engine + end-to-end-encrypted cloud inbox (chosen) | Credentials never leave the laptop; the cloud holds ciphertext; free tiers suffice; no inbound port | Laptop must be on for new scans and to apply actions; server cannot search content; key handling to build |
| Same, plaintext cloud copy behind sign-in | Simplest; server-side search | Provider, a leaked key or a wrong policy exposes readable company content |
| Same, copy only the redacted (tokenized) text | Almost no extra work; no personal data in the cloud | The phone shows `[PERSON_2]` instead of names |
| Whole app in the cloud (host, database, scheduler) | Works with the laptop off | Company credentials and raw content in the cloud; always-on compute costs; free tiers sleep |
| Company VPN and remote desktop to the laptop | No code; the company controls it | Poor on a phone; laptop must be on; depends on what the company offers |
| Tunnel service or an open LAN port to the laptop | Little code | Exposes the laptop; a third party relays the traffic |

## Consequences

- Positive: the queue can be read and acted on from anywhere; credentials and secrets never leave the laptop; a breach of the cloud project exposes ciphertext; expected cost is $0 on free tiers (if a limit is reached, a paid tier is about $25 a month; check when building).
- Negative / accepted costs:
  - New scans and queued actions wait while the laptop is off or asleep; the phone shows the last synced copy.
  - The laptop's setup must keep WSL, Docker and the host running (keep-awake, start on sign-in).
  - Free projects pause after a period of inactivity; daily sync keeps them active.
  - A second sign-in (Supabase plus TOTP) and one passphrase per instance to remember.
- Amends:
  - ADR-0011 §1 and §4: work content may leave the laptop only as ciphertext in the work instance's own cloud project; nothing else changes.
  - ADR-0010 §5: the phone signs in through the instance's Supabase project; the laptop keeps its local account.
- Follow-ups:
  - Whether company content may be stored, even encrypted, in a personal cloud account is the lead's call under the employer's policy. It is tracked in STATUS like the gateway approval (ADR-0016).
  - Option 3, pending until promoted: several users, each with their own engine and credentials, sharing and assignment through a grants table. With end-to-end encryption, sharing would need per-item keys wrapped for each recipient; at that point hosting in a company-approved environment with plaintext and role-based access is likely simpler. A new ADR decides it.
  - One identity for the laptop and the phone.

## How we will know it was wrong

- Any plaintext company content, secret or code is found in a cloud row, a push payload or a log: stop sync and fix before re-enabling.
- Unlocking or signing in on the phone becomes daily friction: revisit the remembered-device lifetime.
- The laptop is off or unreachable so often that the phone copy is usually stale: revisit hosting the engine (with the employer's approval).
- The free tier pauses or hits limits in normal use: move to a paid tier or another provider.
