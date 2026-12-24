import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, ApiError, onSessionLost, refreshAntiforgery } from '../api/client';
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

/** A 401 means the server has already dropped the session, which is what the user asked for. */
async function endSession(): Promise<void> {
  try {
    await api<undefined>('/session', 'DELETE');
  } catch (error) {
    if (!(error instanceof ApiError && error.status === 401)) {
      throw error;
    }
  }
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);
  const [ended, setEnded] = useState(false);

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

  // Only a signed-in page can lose its session; a wrong password is a 401 too, but nobody is signed in then.
  useEffect(() => {
    if (me === null) {
      return undefined;
    }
    return onSessionLost(() => {
      setMe(null);
      setEnded(true);
    });
  }, [me]);

  const signIn = useCallback(async (userId: string, password: string) => {
    await refreshAntiforgery();
    await api<undefined>('/session', 'POST', { userId, password });
    await refreshAntiforgery();
    setMe(await loadMe());
    setEnded(false);
  }, []);

  const signOut = useCallback(async () => {
    await endSession();
    await refreshAntiforgery();
    setMe(null);
    setEnded(false);
  }, []);

  const session = useMemo<Session>(() => ({
    me,
    loading,
    ended,
    signIn,
    signOut,
    can: (capability) => me?.capabilities.some((c) => c.capability === capability && c.allowed) ?? false,
  }), [me, loading, ended, signIn, signOut]);

  return <SessionContext.Provider value={session}>{children}</SessionContext.Provider>;
}
