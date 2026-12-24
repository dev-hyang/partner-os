import { useState, type FormEvent } from 'react';
import { ApiError } from '../api/client';
import { useSession } from './session';

export function SignInPage() {
  const { signIn, ended } = useSession();
  const [userId, setUserId] = useState('local');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await signIn(userId, password);
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : 'Sign-in failed. Is the host running?');
      setPassword('');
    } finally {
      setBusy(false);
    }
  }

  return (
    <main id="main" className="sign-in">
      <h1>Partner OS</h1>
      <p className="muted">Sign in to the review queue.</p>
      {ended && !error && <p role="alert">Your session ended. Sign in again.</p>}
      <form onSubmit={submit} aria-describedby={error ? 'sign-in-error' : undefined}>
        <label htmlFor="user">User</label>
        <input id="user" autoComplete="username" value={userId} onChange={(e) => setUserId(e.target.value)} required />
        <label htmlFor="password">Password</label>
        <input id="password" type="password" autoComplete="current-password" value={password}
          onChange={(e) => setPassword(e.target.value)} required />
        {error && <p id="sign-in-error" role="alert" className="error">{error}</p>}
        <button type="submit" disabled={busy}>{busy ? 'Signing in…' : 'Sign in'}</button>
      </form>
    </main>
  );
}
