import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { GeneralDocument, GeneralView } from '../api/settings';

/** "saved", "stale" (the newer copy is loaded), or the problem to show in the form. */
export type SaveResult = 'saved' | 'stale' | { problem: string };

/** The General tab's document (PRD S1 §5.6). */
export function useGeneral() {
  const [view, setView] = useState<GeneralView | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => api<GeneralView>('/settings/general').then(
    (next) => { setView(next); setError(null); },
    (e: unknown) => setError(e instanceof Error ? e.message : 'Could not load the settings.'),
  ), []);

  useEffect(() => { void reload(); }, [reload]);

  const save = useCallback(async (document: GeneralDocument, baseVersion: number): Promise<SaveResult> => {
    try {
      await api('/settings/general', 'PUT', { baseVersion, document });
      await reload();
      return 'saved';
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 409)) return { problem: e instanceof Error ? e.message : 'Saving failed.' };
      await reload();
      return 'stale';
    }
  }, [reload]);

  return { view, error, reload, save };
}
