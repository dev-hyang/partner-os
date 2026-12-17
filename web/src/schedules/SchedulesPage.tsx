import { useState } from 'react';
import { Link } from 'react-router';
import type { Schedule, ScheduleInput } from '../api/scheduling';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { ScanNowForm } from './ScanNowForm';
import { ScheduleCard } from './ScheduleCard';
import { ScheduleForm } from './ScheduleForm';
import { useSchedules } from './useSchedules';

/** Schedules and Scan now (PRD S1 §5.4, US-7). Maintainers edit; Members scan; everyone can look. */
export function SchedulesPage() {
  const session = useSession();
  const { view, error, save, pauseAll } = useSchedules();
  const [editing, setEditing] = useState<Schedule | 'new' | null>(null);
  const [note, setNote] = useState<string | null>(null);
  const editBlocked = blockedReason(session, 'settings.edit');
  const scanBlocked = blockedReason(session, 'scans.run');

  async function onSave(input: ScheduleInput) {
    const problem = await save(input, editing === 'new' ? undefined : editing?.id);
    if (problem === null) {
      setNote(editing === 'new' ? 'Schedule created.' : 'Schedule saved.');
      setEditing(null);
    }
    return problem;
  }

  return (
    <main id="main" tabIndex={-1}>
      <h1>Schedules</h1>
      <p><Link to="/runs">Run log</Link></p>
      {error && <p role="alert" className="error">{error}</p>}
      {note && <p role="status" className="notice">{note}</p>}
      {editBlocked && <p className="muted" id="schedules-blocked">Editing unavailable: {editBlocked}.</p>}
      <div className="row">
        <button type="button" disabled={editBlocked !== null || editing !== null} onClick={() => { setNote(null); setEditing('new'); }}
          aria-describedby={editBlocked ? 'schedules-blocked' : undefined}>New schedule</button>
        <button type="button" className="secondary" disabled={editBlocked !== null || !view?.schedules.some((s) => s.enabled)}
          onClick={() => void pauseAll().then(setNote)} aria-describedby={editBlocked ? 'schedules-blocked' : undefined}>Pause all</button>
      </div>
      {editing !== null && view && (
        <ScheduleForm key={editing === 'new' ? 'new' : `${editing.id}-${editing.revision}`} schedule={editing === 'new' ? null : editing}
          sources={view.sources} onSave={onSave} onCancel={() => setEditing(null)} />
      )}
      {!view && !error && <p role="status">Loading…</p>}
      {view && view.schedules.length === 0 && <p>No schedules yet.</p>}
      <ul className="queue" aria-label="Schedules">
        {view?.schedules.map((s) => (
          <ScheduleCard key={s.id} schedule={s} blocked={editBlocked} onEdit={() => { setNote(null); setEditing(s); }} />
        ))}
      </ul>
      {view && <ScanNowForm sources={view.sources} blocked={scanBlocked} onQueued={() => undefined} />}
    </main>
  );
}
