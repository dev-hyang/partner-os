import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { ScheduleInput, SchedulesView } from '../api/scheduling';
import { CHANGED, failed, type Status } from '../ui/StatusBanner';

function message(e: unknown, fallback: string): string {
  return e instanceof Error ? e.message : fallback;
}

export type SaveResult = { kind: 'saved' } | { kind: 'stale'; latest: SchedulesView | null } | { kind: 'problem'; problem: string };

const PAUSED: Status = { tone: 'ok', title: 'All schedules paused.', text: 'Audited. Nothing runs on its own until you choose Resume all.' };
const RESUMED: Status = { tone: 'ok', title: 'Schedules resumed.', text: 'Audited. Fires that passed during the pause are not caught up.' };

/**
 * The schedules page's data (PRD S1 §5.4): the list, and the calls that change it. Each change reloads the list,
 * so the page always shows the server's next fire times and revisions. A 409 means someone else saved first.
 */
export function useSchedules() {
  const [view, setView] = useState<SchedulesView | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback((): Promise<SchedulesView | null> => api<SchedulesView>('/schedules').then(
    (next) => { setView(next); setError(null); return next; },
    (e: unknown) => { setError(message(e, 'Could not load the schedules.')); return null; },
  ), []);

  useEffect(() => { void reload(); }, [reload]);

  /** Saves and reloads. A conflict returns the newer list, for the form to load; a problem is shown in the form. */
  const save = useCallback(async (input: ScheduleInput, id?: string): Promise<SaveResult> => {
    try {
      await (id ? api(`/schedules/${id}`, 'PUT', input) : api('/schedules', 'POST', input));
      await reload();
      return { kind: 'saved' };
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) return { kind: 'stale', latest: await reload() };
      return { kind: 'problem', problem: message(e, 'Saving failed.') };
    }
  }, [reload]);

  const setPaused = useCallback(async (paused: boolean): Promise<Status> => {
    try {
      await api(`/schedules/${paused ? 'pause-all' : 'resume-all'}`, 'POST', {});
      await reload();
      return paused ? PAUSED : RESUMED;
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 409)) return failed(e, 'That could not be changed.');
      await reload();
      return { ...CHANGED, title: 'Nothing changed.' };
    }
  }, [reload]);

  return { view, error, reload, save, setPaused };
}
