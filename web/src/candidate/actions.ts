import { api, ApiError } from '../api/client';
import type { ActionResponse } from '../api/types';

export type ActionName = 'accept' | 'dismiss' | 'snooze' | 'reopen' | 'merge' | 'split' | 'correct';

/** What happened, in words for the live region. A stale version is its own case: the page reloads the item. */
export type ActionResult =
  | { kind: 'done'; response: ActionResponse }
  | { kind: 'stale'; message: string }
  | { kind: 'failed'; message: string };

const STALE = 'This candidate changed since you loaded it. It has been reloaded; check it and try again.';

/** POSTs one review action (ADR-0019 §3). The body always carries the version the reviewer saw. */
export async function runAction(id: string, action: ActionName, body: Record<string, unknown>): Promise<ActionResult> {
  try {
    const response = await api<ActionResponse>(`/candidates/${encodeURIComponent(id)}/${action}`, 'POST', body);
    return { kind: 'done', response };
  } catch (error) {
    if (error instanceof ApiError && error.status === 409 && error.message.startsWith('This candidate changed')) {
      return { kind: 'stale', message: STALE };
    }
    return { kind: 'failed', message: error instanceof Error ? error.message : 'The action failed.' };
  }
}

/** What each state allows (mirrors Candidate.cs; the server decides). */
export function allowed(state: string): Record<ActionName, boolean> {
  const open = state === 'open' || state === 'snoozed';
  return {
    accept: open,
    dismiss: open,
    snooze: open,
    merge: open,
    reopen: state === 'accepted' || state === 'dismissed' || state === 'snoozed',
    split: state !== 'merged',
    correct: state !== 'merged',
  };
}
