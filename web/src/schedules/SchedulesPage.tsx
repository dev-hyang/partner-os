import { useState } from 'react';
import { Link } from 'react-router';
import type { Schedule, ScheduleInput } from '../api/scheduling';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { CHANGED, StatusBanner, type Status } from '../ui/StatusBanner';
import { PausedNotice } from './PausedNotice';
import { ScanNowForm } from './ScanNowForm';
import { ScheduleCard } from './ScheduleCard';
import { ScheduleForm } from './ScheduleForm';
import { useSchedules } from './useSchedules';

const KEPT = 'Audited and kept in Settings → Schedules, where an Owner can restore an earlier version.';

/** What is being edited, and the result of the last action. After a conflict the form reopens on the newer copy. */
function useEditing(save: ReturnType<typeof useSchedules>['save']) {
  const [editing, setEditing] = useState<Schedule | 'new' | null>(null);
  const [status, setStatus] = useState<Status | null>(null);
  const edit = (next: Schedule | 'new' | null) => { setStatus(null); setEditing(next); };

  async function onSave(input: ScheduleInput): Promise<string | null> {
    const id = editing === 'new' ? undefined : editing?.id;
    const result = await save(input, id);
    if (result.kind === 'problem') return result.problem;
    if (result.kind === 'saved') {
      setStatus({ tone: 'ok', title: id ? 'Schedule saved.' : 'Schedule created.', text: KEPT });
      setEditing(null);
    } else {
      setStatus(CHANGED);
      setEditing(result.latest?.schedules.find((s) => s.id === id) ?? null);
    }
    return null;
  }

  return { editing, edit, status, setStatus, onSave };
}

/** Schedules and Scan now (PRD S1 §5.4, US-7). Maintainers edit; Members scan; everyone can look. */
export function SchedulesPage() {
  const session = useSession();
  const { view, error, save, setPaused } = useSchedules();
  const { editing, edit, status, setStatus, onSave } = useEditing(save);
  const editBlocked = blockedReason(session, 'settings.edit');
  const scanBlocked = blockedReason(session, 'scans.run');
  const described = editBlocked ? 'schedules-blocked' : undefined;

  return (
    <main id="main" tabIndex={-1}>
      <h1>Schedules</h1>
      <p><Link to="/runs">Run log</Link> · <Link to="/settings/schedules">History</Link></p>
      {error && <p role="alert" className="error">{error}</p>}
      <StatusBanner status={status} onClose={() => setStatus(null)} />
      {editBlocked && <p className="muted" id="schedules-blocked">Editing unavailable: {editBlocked}.</p>}
      {view?.paused && <PausedNotice paused={view.paused} blocked={editBlocked} onResume={() => void setPaused(false).then(setStatus)} />}
      <div className="row">
        <button type="button" disabled={editBlocked !== null || editing !== null} onClick={() => edit('new')} aria-describedby={described}>New schedule</button>
        {view && !view.paused && (
          <button type="button" className="secondary" disabled={editBlocked !== null} onClick={() => void setPaused(true).then(setStatus)}
            aria-describedby={described}>Pause all</button>
        )}
      </div>
      {editing !== null && view && (
        <ScheduleForm key={editing === 'new' ? 'new' : `${editing.id}-${editing.revision}`} schedule={editing === 'new' ? null : editing}
          sources={view.sources} onSave={onSave} onCancel={() => edit(null)} />
      )}
      {!view && !error && <p role="status">Loading…</p>}
      {view && view.schedules.length === 0 && <p>No schedules yet.</p>}
      <ul className="queue" aria-label="Schedules">
        {view?.schedules.map((s) => <ScheduleCard key={s.id} schedule={s} blocked={editBlocked} onEdit={() => edit(s)} />)}
      </ul>
      {view && <ScanNowForm sources={view.sources} blocked={scanBlocked} onQueued={() => undefined} />}
    </main>
  );
}
