import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { ScheduleInput, SchedulesView } from '../api/scheduling';

function message(e: unknown, fallback: string): string {
  return e instanceof Error ? e.message : fallback;
}

/**
 * The schedules page's data (PRD S1 §5.4): the list, and the calls that change it. Each change reloads the list,
 * so the page always shows the server's next fire times and revisions. A 409 means someone else saved first.
 */
export function useSchedules() {
  const [view, setView] = useState<SchedulesView | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => api<SchedulesView>('/schedules').then(
    (next) => { setView(next); setError(null); },
    (e: unknown) => setError(message(e, 'Could not load the schedules.')),
  ), []);

  useEffect(() => { void reload(); }, [reload]);

  /** Saves and reloads; returns the problem to show next to the form, or null when it saved. */
  const save = useCallback(async (input: ScheduleInput, id?: string): Promise<string | null> => {
    try {
      await (id ? api(`/schedules/${id}`, 'PUT', input) : api('/schedules', 'POST', input));
      await reload();
      return null;
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) await reload();
      return message(e, 'Saving failed.');
    }
  }, [reload]);

  const pauseAll = useCallback(async (): Promise<string> => {
    try {
      const result = await api<{ paused: number }>('/schedules/pause-all', 'POST', {});
      await reload();
      return `Paused ${result.paused} schedule${result.paused === 1 ? '' : 's'}.`;
    } catch (e) {
      return message(e, 'Pausing failed.');
    }
  }, [reload]);

  return { view, error, reload, save, pauseAll };
}
