import { useCallback, useState } from 'react';
import { api } from '../api/client';

export type Control = 'retry' | 'cancel' | 'acknowledge';

const DONE: Record<Control, string> = {
  retry: 'Retry queued. It appears at the top of the run log.',
  cancel: 'Cancelling. The run stops after its current step.',
  acknowledge: 'Acknowledged.',
};

/** Retry, cancel and acknowledge a run (PRD S1 §5.4); calls onDone so the caller reloads. */
export function useRunControls(onDone: () => void) {
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<{ text: string; error: boolean } | null>(null);

  const run = useCallback(async (id: string, control: Control) => {
    setBusy(true);
    try {
      await api(`/runs/${id}/${control}`, 'POST', {});
      setNote({ text: DONE[control], error: false });
      onDone();
    } catch (e) {
      setNote({ text: e instanceof Error ? e.message : 'That did not work.', error: true });
    } finally {
      setBusy(false);
    }
  }, [onDone]);

  return { busy, note, run };
}
