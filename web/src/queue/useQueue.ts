import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import type { QueueFilter, QueueItem, QueuePage } from '../api/types';

export function queuePath(filter: QueueFilter, cursor?: string | null): string {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(filter)) {
    if (value !== '') {
      query.set(key, value);
    }
  }
  if (cursor) {
    query.set('cursor', cursor);
  }
  const text = query.toString();
  return text ? `/candidates?${text}` : '/candidates';
}

interface QueueState {
  key: string;
  items: QueueItem[];
  next: string | null;
  loading: boolean;
  error: string | null;
}

/** The first page for a filter, and "load more" by keyset cursor (ADR-0019 §1). */
export function useQueue(filter: QueueFilter) {
  const key = queuePath(filter);
  const [loaded, setState] = useState<QueueState>({ key: '', items: [], next: null, loading: true, error: null });
  // Keyed by the filter it was loaded for: a new filter reads as loading without a reset inside the effect.
  const state = loaded.key === key ? loaded : { key, items: [], next: null, loading: true, error: null };

  useEffect(() => {
    let live = true;
    api<QueuePage>(key)
      .then((page) => live && setState({ key, items: page.items, next: page.nextCursor, loading: false, error: null }))
      .catch((error: Error) => live && setState({ key, items: [], next: null, loading: false, error: error.message }));
    return () => {
      live = false;
    };
  }, [key]);

  const loadMore = useCallback(async () => {
    if (!state.next) {
      return;
    }
    setState((s) => ({ ...s, loading: true }));
    try {
      const page = await api<QueuePage>(queuePath(filter, state.next));
      setState((s) => ({ key, items: [...s.items, ...page.items], next: page.nextCursor, loading: false, error: null }));
    } catch (error) {
      setState((s) => ({ ...s, loading: false, error: (error as Error).message }));
    }
  }, [filter, key, state.next]);

  return { ...state, loadMore };
}
