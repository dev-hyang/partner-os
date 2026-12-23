import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { SourcesView } from '../api/settings';
import { CHANGED, failed, type Status } from '../ui/StatusBanner';

/** The Sources tab: the switches and each source's last scan (PRD S1 §5.6). */
export function useSources() {
  const [view, setView] = useState<SourcesView | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => api<SourcesView>('/settings/sources').then(
    (next) => { setView(next); setError(null); },
    (e: unknown) => setError(e instanceof Error ? e.message : 'Could not load the sources.'),
  ), []);

  useEffect(() => { void reload(); }, [reload]);

  const turn = useCallback(async (name: string, enabled: boolean): Promise<Status> => {
    try {
      await api('/settings/sources', 'PUT', { baseVersion: view?.version ?? 0, document: { sources: [{ id: name, enabled }] } });
      await reload();
      const next = enabled ? 'The next scan reads it again, from where it stopped.' : 'Scans skip it from the next one on. A scan that is already running finishes.';
      return { tone: 'ok', title: `${name} is ${enabled ? 'on' : 'off'}.`, text: `${next} Audited and kept as a new version.` };
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 409)) return failed(e, 'Saving failed.');
      await reload();
      return CHANGED;
    }
  }, [reload, view]);

  return { view, error, reload, turn };
}
