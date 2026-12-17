import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { RunItem, RunPage } from '../api/scheduling';

/** How often the run log refreshes while a run is still running. */
export const POLL_MS = 5000;

/** The run log, newest first (PRD S1 §5.4). Refreshes the first page while any shown run is still running. */
export function useRuns() {
  const [items, setItems] = useState<RunItem[]>([]);
  const [next, setNext] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadFirst = useCallback(() => api<RunPage>('/runs').then(
    (page) => { setItems(page.items); setNext(page.next); setError(null); setLoading(false); },
    (e: unknown) => { setError(e instanceof Error ? e.message : 'Could not load the run log.'); setLoading(false); },
  ), []);

  useEffect(() => { void loadFirst(); }, [loadFirst]);

  const running = items.some((r) => r.status === 'running');
  useEffect(() => {
    if (!running) return undefined;
    const timer = setInterval(() => void loadFirst(), POLL_MS);
    return () => clearInterval(timer);
  }, [running, loadFirst]);

  const loadMore = useCallback(() => {
    if (!next) return;
    setLoading(true);
    api<RunPage>(`/runs?cursor=${encodeURIComponent(next)}`).then(
      (page) => { setItems((current) => [...current, ...page.items]); setNext(page.next); setLoading(false); },
      (e: unknown) => { setError(e instanceof Error ? e.message : 'Could not load more runs.'); setLoading(false); },
    );
  }, [next]);

  return { items, next, loading, error, loadMore, reload: loadFirst };
}
