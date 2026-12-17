import { useCallback, useState } from 'react';
import { useNavigate } from 'react-router';
import { runAction, type ActionName } from './actions';

export interface Notice {
  text: string;
  tone: 'ok' | 'error';
  link?: { to: string; label: string };
}

export type Run = (action: ActionName, body: Record<string, unknown>, success: string, next?: string) => Promise<void>;

/**
 * Runs review actions for one Candidate: one at a time, a notice in a live region, and a reload after every outcome
 * so the page shows the server's state (US-5). A merge moves on to its target.
 */
export function useActions(id: string, reload: () => void) {
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);

  const run = useCallback<Run>(async (action, body, success, next) => {
    setBusy(true);
    const result = await runAction(id, action, body);
    setBusy(false);
    if (result.kind === 'done') {
      const created = result.response.created;
      setNotice({ text: success, tone: 'ok', link: created ? { to: `/candidates/${created}`, label: 'Open the new candidate' } : undefined });
      if (next) {
        void navigate(next);
        return;
      }
    } else {
      setNotice({ text: result.message, tone: 'error' });
    }
    reload();
  }, [id, navigate, reload]);

  return { busy, notice, run };
}
