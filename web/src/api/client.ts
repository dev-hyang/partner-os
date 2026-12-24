// The only way the app talks to the host: same-origin fetch with the session cookie, the antiforgery header on every
// unsafe call (ADR-0019 §2), and problem+json errors turned into ApiError.

export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, title: string) {
    super(title);
    this.name = 'ApiError';
    this.status = status;
  }
}

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);
let antiforgeryToken: string | null = null;
let sessionLost: (() => void) | null = null;

/** Calls the listener whenever a call answers 401: the session expired, or its account is gone (a demo reset). */
export function onSessionLost(listener: () => void): () => void {
  sessionLost = listener;
  return () => {
    sessionLost = null;
  };
}

/** Fetches a fresh token. Call after sign-in and sign-out: the token is bound to who is signed in. */
export async function refreshAntiforgery(): Promise<void> {
  const response = await fetch('/api/v1/antiforgery', { credentials: 'same-origin' });
  if (!response.ok) {
    throw new ApiError(response.status, 'Could not start a secure session.');
  }
  antiforgeryToken = ((await response.json()) as { token: string }).token;
}

async function problemTitle(response: Response): Promise<string> {
  try {
    const body = (await response.json()) as { title?: string };
    return body.title ?? response.statusText;
  } catch {
    return response.statusText || `Request failed (${response.status})`;
  }
}

export async function api<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (!SAFE_METHODS.has(method)) {
    if (antiforgeryToken === null) {
      await refreshAntiforgery();
    }
    headers['X-CSRF-TOKEN'] = antiforgeryToken ?? '';
  }

  const response = await fetch(`/api/v1${path}`, {
    method,
    headers,
    credentials: 'same-origin',
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) {
    if (response.status === 401) {
      antiforgeryToken = null; // bound to the user who is no longer signed in
      sessionLost?.();
    }
    throw new ApiError(response.status, await problemTitle(response));
  }
  return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
}

/** Test hook: forget the cached token. */
export function resetAntiforgery(): void {
  antiforgeryToken = null;
}
