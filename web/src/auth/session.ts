import { createContext, useContext } from 'react';
import type { Me } from '../api/types';

export interface Session {
  me: Me | null;
  loading: boolean;
  signIn: (userId: string, password: string) => Promise<void>;
  signOut: () => Promise<void>;
  /** True when the signed-in user has the capability (PRD §5.6). The server checks again on every call. */
  can: (capability: string) => boolean;
}

export const SessionContext = createContext<Session | null>(null);

export function useSession(): Session {
  const session = useContext(SessionContext);
  if (session === null) {
    throw new Error('useSession must be used inside SessionProvider');
  }
  return session;
}
