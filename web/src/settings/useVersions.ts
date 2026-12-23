import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { SettingsTab, SettingsVersion } from '../api/settings';
import { CHANGED, failed, type Status } from '../ui/StatusBanner';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

/** A schedule change becomes a version through the outbox, a second or two later (ADR-0020). */
const TRIES = 6;
const PAUSE_MS = 1000;

/** A settings tab's history and its restore (US-9). Loads nothing when the user may not see it. */
export function useVersions(tab: SettingsTab, allowed: boolean, changed: number) {
  const [versions, setVersions] = useState<SettingsVersion[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  /** Loads the history and returns the newest version's number. */
  const load = useCallback(() => api<{ versions: SettingsVersion[] }>(`/settings/${tab}/versions`).then(
    ({ versions: next }) => { setVersions(next); setError(null); return next[0]?.version ?? 0; },
    (e: unknown) => { setError(e instanceof Error ? e.message : 'Could not load the history.'); return 0; },
  ), [tab]);

  useEffect(() => { if (allowed) void load(); }, [allowed, load, changed]);

  const restore = useCallback(async (version: number): Promise<Status> => {
    const base = versions?.[0]?.version ?? 0;
    try {
      await api(`/settings/${tab}/restore`, 'POST', { version, baseVersion: base });
      let latest = await load();
      for (let i = 1; latest <= base && i < TRIES; i++) {
        await wait(PAUSE_MS);
        latest = await load();
      }
      const listed = latest > base ? `It is now version ${latest}.` : 'It appears in the history shortly.';
      return { tone: 'ok', title: `Version ${version} restored.`, text: `${listed} Audited; restore version ${base} to undo it.` };
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 409)) return failed(e, 'Restoring failed.');
      await load();
      return CHANGED;
    }
  }, [load, tab, versions]);

  return { versions, error, restore };
}
