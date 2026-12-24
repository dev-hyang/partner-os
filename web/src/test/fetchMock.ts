import { vi } from 'vitest';

export interface Call {
  url: string;
  method: string;
  headers: Record<string, string>;
  body: unknown;
}

type Handler = (call: Call) => { status: number; body?: unknown; headers?: Record<string, string> } | undefined;

/** Replaces fetch with a router over the handlers; unmatched calls answer 404. Records every call. */
export function mockFetch(handler: Handler): Call[] {
  const calls: Call[] = [];
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const call: Call = {
      url: String(input),
      method: init?.method ?? 'GET',
      headers: (init?.headers ?? {}) as Record<string, string>,
      body: init?.body ? JSON.parse(String(init.body)) : undefined,
    };
    calls.push(call);
    const answer: ReturnType<Handler> & object = handler(call) ?? { status: 404, body: { title: 'Not found' } };
    return new Response(answer.body === undefined ? null : JSON.stringify(answer.body), {
      status: answer.status,
      headers: { 'Content-Type': 'application/json', ...answer.headers },
    });
  });
  return calls;
}

export const me = {
  userId: 'local',
  capabilities: [
    { capability: 'queue.view', allowed: true, reason: null },
    { capability: 'queue.act', allowed: true, reason: null },
  ],
};

export function item(overrides: Record<string, unknown> = {}) {
  return {
    id: '00000000-0000-0000-0000-00000000000a',
    state: 'open',
    type: 'incident',
    urgency: 'high',
    needsHuman: false,
    reasons: [],
    signals: 2,
    sources: ['email', 'chat'],
    title: 'Card sync stalls for Contoso',
    summary: 'Sam Ortiz reports the card sync job stalls',
    confidence: 0.91,
    flags: { injection: false, disagreement: false, secrets: 0 },
    latestMessageAt: '2026-12-16T09:00:00Z',
    updatedAt: '2026-12-16T10:00:00Z',
    version: 7,
    review: { snoozedUntil: null, dismissReason: null, mergedInto: null },
    ...overrides,
  };
}
