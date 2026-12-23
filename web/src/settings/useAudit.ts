import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { AuditItem, AuditPage } from '../api/settings';

/** The audit trail, newest first, one page at a time. */
export function useAudit() {
  const [items, setItems] = useState<AuditItem[]>([]);
  const [last, setLast] = useState<Pick<AuditPage, 'scope' | 'next'> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback((cursor: string | null) => api<AuditPage>(cursor ? `/audit?cursor=${encodeURIComponent(cursor)}` : '/audit').then(
    (page) => {
      setItems((current) => (cursor ? [...current, ...page.items] : page.items));
      setLast(page);
      setError(null);
      setLoading(false);
    },
    (e: unknown) => { setError(e instanceof Error ? e.message : 'Could not load the audit trail.'); setLoading(false); },
  ), []);

  useEffect(() => { void load(null); }, [load]);

  const next = last?.next ?? null;
  const loadMore = useCallback(() => {
    if (!next) return;
    setLoading(true);
    void load(next);
  }, [next, load]);

  return { items, scope: last?.scope ?? null, next, loading, error, loadMore };
}
