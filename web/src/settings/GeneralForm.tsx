import { useState, type FormEvent } from 'react';
import type { GeneralDocument, GeneralView } from '../api/settings';
import { readable } from './describe';
import { WorkingHoursFields } from './WorkingHoursFields';

interface Props {
  view: GeneralView;
  blocked: string | null;
  /** The problem to show, or null when the form is done. */
  onSave: (document: GeneralDocument) => Promise<string | null>;
}

/** The General tab's fields (PRD S1 §5.6). The server validates; its message names the field it refused. */
export function GeneralForm({ view, blocked, onSave }: Props) {
  const [doc, setDoc] = useState(view.document);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (patch: Partial<GeneralDocument>) => setDoc((current) => ({ ...current, ...patch }));
  const field = problem?.split(':')[0];
  const off = blocked !== null;
  const attributes = (name: string, hint?: string) => ({
    disabled: off,
    'aria-invalid': field === name || undefined,
    'aria-describedby': [off && 'general-blocked', field === name && 'general-problem', hint].filter(Boolean).join(' ') || undefined,
  });

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    const result = await onSave(doc);
    setBusy(false);
    setProblem(result);
  }

  return (
    <form className="action-form" onSubmit={(e) => void submit(e)} aria-label="General settings">
      {off && <p className="muted" id="general-blocked">Editing unavailable: {blocked}.</p>}
      {problem && <p id="general-problem" role="alert" className="error">{readable(problem)}</p>}
      <label htmlFor="g-name">Workspace name</label>
      <input id="g-name" value={doc.name} maxLength={100} required onChange={(e) => set({ name: e.target.value })} {...attributes('name')} />
      <label htmlFor="g-tz">Time zone (IANA, for example America/Chicago)</label>
      <input id="g-tz" value={doc.timeZone} spellCheck={false} required onChange={(e) => set({ timeZone: e.target.value })} {...attributes('timeZone')} />
      <WorkingHoursFields hours={doc.workingHours} disabled={off} describedBy={field === 'workingHours' ? 'general-problem' : undefined}
        onChange={(workingHours) => set({ workingHours })} />
      <label htmlFor="g-days">Keep run records for (days)</label>
      <input id="g-days" type="number" min={view.minRetentionDays} max={view.maxRetentionDays} required value={doc.runRetentionDays}
        onChange={(e) => set({ runRetentionDays: Number(e.target.value) })} {...attributes('runRetentionDays', 'g-days-hint')} />
      <p className="meta" id="g-days-hint">{view.minRetentionDays} to {view.maxRetentionDays}. Older runs are deleted for good within a day. Failed runs nobody acknowledged stay longer.</p>
      <div className="row"><button type="submit" disabled={off || busy} aria-describedby={off ? 'general-blocked' : undefined}>{busy ? 'Saving…' : 'Save'}</button></div>
    </form>
  );
}
