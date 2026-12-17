import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, ApiError, refreshAntiforgery } from '../api/client';
import type { Me } from '../api/types';
import { SessionContext, type Session } from './session';

async function loadMe(): Promise<Me | null> {
  try {
    return await api<Me>('/me/capabilities');
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return null;
    }
    throw error;
  }
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let live = true;
    loadMe()
      .then((value) => live && setMe(value))
      .catch(() => live && setMe(null))
      .finally(() => live && setLoading(false));
    return () => {
      live = false;
    };
  }, []);

  const signIn = useCallback(async (userId: string, password: string) => {
    await refreshAntiforgery();
    await api<undefined>('/session', 'POST', { userId, password });
    await refreshAntiforgery();
    setMe(await loadMe());
  }, []);

  const signOut = useCallback(async () => {
    await api<undefined>('/session', 'DELETE');
    await refreshAntiforgery();
    setMe(null);
  }, []);

  const session = useMemo<Session>(() => ({
    me,
    loading,
    signIn,
    signOut,
    can: (capability) => me?.capabilities.some((c) => c.capability === capability && c.allowed) ?? false,
  }), [me, loading, signIn, signOut]);

  return <SessionContext.Provider value={session}>{children}</SessionContext.Provider>;
}
