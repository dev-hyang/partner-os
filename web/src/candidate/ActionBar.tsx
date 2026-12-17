import { useState } from 'react';
import type { QueueItem } from '../api/types';
import { allowed } from './actions';
import { DismissForm, MergeForm, SnoozeForm } from './ActionForms';
import type { Run } from './useActions';

type Panel = 'dismiss' | 'snooze' | 'merge' | null;

interface Props {
  item: QueueItem;
  busy: boolean;
  run: Run;
  /** Why the user may not act (for example "Requires Member"); null when they may. */
  blocked: string | null;
}

/** The review actions (ADR-0019 §3, §9): native buttons, a reason shown as text when they are unavailable. */
export function ActionBar({ item, busy, run, blocked }: Props) {
  const [panel, setPanel] = useState<Panel>(null);
  const can = allowed(item.state);
  const off = (name: keyof typeof can) => busy || blocked !== null || !can[name];
  const toggle = (next: Panel) => setPanel((current) => (current === next ? null : next));
  const form = { version: item.version, busy, run, onCancel: () => setPanel(null) };

  return (
    <section aria-labelledby="actions-heading" className="actions">
      <h2 id="actions-heading">Actions</h2>
      {blocked && <p className="muted" id="actions-blocked">Actions unavailable: {blocked}.</p>}
      <div className="row" aria-describedby={blocked ? 'actions-blocked' : undefined}>
        <button type="button" disabled={off('accept')} onClick={() => void run('accept', { version: item.version }, 'Accepted.')}>Accept</button>
        <button type="button" className="secondary" disabled={off('dismiss')} aria-expanded={panel === 'dismiss'} onClick={() => toggle('dismiss')}>Dismiss…</button>
        <button type="button" className="secondary" disabled={off('snooze')} aria-expanded={panel === 'snooze'} onClick={() => toggle('snooze')}>Snooze…</button>
        <button type="button" className="secondary" disabled={off('merge')} aria-expanded={panel === 'merge'} onClick={() => toggle('merge')}>Merge into…</button>
        <button type="button" className="secondary" disabled={off('reopen')} onClick={() => void run('reopen', { version: item.version }, 'Reopened.')}>Reopen</button>
      </div>
      {panel === 'dismiss' && !off('dismiss') && <DismissForm {...form} />}
      {panel === 'snooze' && !off('snooze') && <SnoozeForm {...form} />}
      {panel === 'merge' && !off('merge') && <MergeForm {...form} id={item.id} />}
    </section>
  );
}
