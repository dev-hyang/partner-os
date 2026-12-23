import { useEffect, useState } from 'react';
import { api } from '../api/client';

/** Loads a read-only settings view once. */
export function useLoaded<T>(path: string) {
  const [view, setView] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    void api<T>(path).then(setView, (e: unknown) => setError(e instanceof Error ? e.message : 'Could not load this tab.'));
  }, [path]);
  return { view, error };
}

