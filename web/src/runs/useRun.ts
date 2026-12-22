import { useCallback, useEffect, useState } from 'react';
import { ApiError, api } from '../api/client';
import type { RunDetail } from '../api/scheduling';
import { POLL_MS } from './useRuns';

/** A retry can link to a run the retention job has removed (PRD S1 §5.4); say so instead of a bare "Not Found". */
export const GONE = 'This run is no longer in the log. Run records are removed after the retention window (90 days unless changed).';

/** One run with its sources and step timeline (US-8); refreshes while it is still running. */
export function useRun(id: string) {
  const [detail, setDetail] = useState<RunDetail | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => api<RunDetail>(`/runs/${id}`).then(
    (next) => { setDetail(next); setError(null); },
    (e: unknown) => setError(e instanceof ApiError && e.status === 404 ? GONE : e instanceof Error ? e.message : 'Could not load the run.'),
  ), [id]);

  useEffect(() => { void reload(); }, [reload]);

  const running = detail?.run.status === 'running';
  useEffect(() => {
    if (!running) return undefined;
    const timer = setInterval(() => void reload(), POLL_MS);
    return () => clearInterval(timer);
  }, [running, reload]);

  return { detail, error, reload };
}
