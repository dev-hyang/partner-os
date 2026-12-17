import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import type { QueuePage } from '../api/types';
import type { Run } from './useActions';

interface FormProps {
  version: number;
  busy: boolean;
  run: Run;
  onCancel: () => void;
}

function tomorrowMorning(): string {
  const date = new Date();
  date.setDate(date.getDate() + 1);
  date.setHours(9, 0, 0, 0);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T09:00`;
}

export function DismissForm({ version, busy, run, onCancel }: FormProps) {
  const [reason, setReason] = useState('');
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run('dismiss', { version, reason }, 'Dismissed.');
  };
  return (
    <form className="action-form" onSubmit={submit}>
      <label htmlFor="dismiss-reason">Why dismiss it? (required)</label>
      <textarea id="dismiss-reason" required maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
      <div className="row">
        <button type="submit" disabled={busy || reason.trim() === ''}>Dismiss</button>
        <button type="button" className="secondary" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}

export function SnoozeForm({ version, busy, run, onCancel }: FormProps) {
  const [until, setUntil] = useState(tomorrowMorning);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run('snooze', { version, until: new Date(until).toISOString() }, `Snoozed until ${new Date(until).toLocaleString()}.`);
  };
  return (
    <form className="action-form" onSubmit={submit}>
      <label htmlFor="snooze-until">Snooze until</label>
      <input id="snooze-until" type="datetime-local" required value={until} onChange={(e) => setUntil(e.target.value)} />
      <div className="row">
        <button type="submit" disabled={busy || until === ''}>Snooze</button>
        <button type="button" className="secondary" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}

/** Lists the other open Candidates by title (untrusted source text, shown as text only). */
export function MergeForm({ version, busy, run, onCancel, id }: FormProps & { id: string }) {
  const [page, setPage] = useState<QueuePage | null>(null);
  const [target, setTarget] = useState('');
  useEffect(() => {
    let live = true;
    api<QueuePage>('/candidates?state=open&limit=100').then((loaded) => live && setPage(loaded)).catch(() => live && setPage({ items: [], nextCursor: null }));
    return () => {
      live = false;
    };
  }, []);
  const options = page?.items.filter((item) => item.id !== id) ?? [];
  const chosen = options.find((item) => item.id === target);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (chosen) {
      void run('merge', { version, targetId: chosen.id, targetVersion: chosen.version }, 'Merged.', `/candidates/${chosen.id}`);
    }
  };
  return (
    <form className="action-form" onSubmit={submit}>
      <label htmlFor="merge-target">Merge into</label>
      <select id="merge-target" required value={target} onChange={(e) => setTarget(e.target.value)} disabled={page === null}>
        <option value="">{page === null ? 'Loading open candidates…' : 'Choose a candidate'}</option>
        {options.map((item) => <option key={item.id} value={item.id}>{item.title ?? 'Untitled'} ({item.urgency ?? 'no urgency'})</option>)}
      </select>
      <div className="row">
        <button type="submit" disabled={busy || !chosen}>Merge</button>
        <button type="button" className="secondary" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}
