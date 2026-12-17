import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { CandidateDetail } from '../api/types';

interface Loaded {
  id: string | undefined;
  detail: CandidateDetail | null;
  error: string | null;
}

/**
 * Loads one Candidate. State is keyed by the id it was loaded for, so a new id reads as loading without a reset inside
 * the effect; `reload` fetches again and keeps showing the current detail until the new one arrives.
 */
export function useCandidate(id: string | undefined) {
  const [loaded, setLoaded] = useState<Loaded>({ id: undefined, detail: null, error: null });
  const [round, setRound] = useState(0);
  useEffect(() => {
    let live = true;
    api<CandidateDetail>(`/candidates/${encodeURIComponent(id ?? '')}`)
      .then((detail) => live && setLoaded({ id, detail, error: null }))
      .catch((caught: Error) => live && setLoaded({ id, detail: null, error: caught.message }));
    return () => {
      live = false;
    };
  }, [id, round]);
  const reload = useCallback(() => setRound((n) => n + 1), []);
  const current = loaded.id === id ? loaded : { detail: null, error: null };
  return { ...current, reload };
}
