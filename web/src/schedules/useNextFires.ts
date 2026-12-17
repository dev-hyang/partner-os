import { useEffect, useState } from 'react';
import { api } from '../api/client';

/** The next 3 fire times of the expression being edited, or why it is invalid (US-7). Waits for typing to pause. */
export function useNextFires(cron: string, timeZone: string) {
  const [result, setResult] = useState<{ fires: string[]; problem: string | null }>({ fires: [], problem: null });

  useEffect(() => {
    let live = true;
    const timer = setTimeout(() => {
      const query = new URLSearchParams({ cron, timeZone });
      api<{ fires: string[] }>(`/schedules/next?${query.toString()}`).then(
        (next) => live && setResult({ fires: next.fires, problem: null }),
        (e: unknown) => live && setResult({ fires: [], problem: e instanceof Error ? e.message : 'Invalid schedule.' }),
      );
    }, 300);
    return () => { live = false; clearTimeout(timer); };
  }, [cron, timeZone]);

  return result;
}
