import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { BatchPreview, BatchResult } from '../api/types';

/**
 * Batch accept (ADR-0019 §6): load the preview on open, then accept the chosen previewed items with its token.
 * The server re-checks each one; a Candidate that changed in between comes back as skipped.
 */
export function useBatch() {
  const [preview, setPreview] = useState<BatchPreview | null>(null);
  const [result, setResult] = useState<BatchResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const fetchPreview = useCallback(() => api<BatchPreview>('/candidates/batch-accept/preview', 'POST', {}).then(
    (next) => { setPreview(next); setResult(null); setError(null); },
    (e: unknown) => setError(e instanceof Error ? e.message : 'The preview failed.'),
  ), []);

  useEffect(() => { void fetchPreview(); }, [fetchPreview]);

  const accept = useCallback(async (ids: string[]) => {
    if (!preview) return;
    setBusy(true);
    try {
      const items = preview.items.filter((i) => ids.includes(i.id)).map((i) => ({ id: i.id, version: i.version }));
      setResult(await api<BatchResult>('/candidates/batch-accept', 'POST', { token: preview.token, items }));
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Batch accept failed.');
    } finally {
      setBusy(false);
    }
  }, [preview]);

  return { preview, result, error, busy, accept, reload: fetchPreview };
}
