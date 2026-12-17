import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { RunDetail } from '../api/scheduling';
import { POLL_MS } from './useRuns';

/** One run with its sources and step timeline (US-8); refreshes while it is still running. */
export function useRun(id: string) {
  const [detail, setDetail] = useState<RunDetail | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => api<RunDetail>(`/runs/${id}`).then(
    (next) => { setDetail(next); setError(null); },
    (e: unknown) => setError(e instanceof Error ? e.message : 'Could not load the run.'),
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
