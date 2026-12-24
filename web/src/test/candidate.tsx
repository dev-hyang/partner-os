import { render } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import type { AccessDecision } from '../api/types';
import { SessionContext, type Session } from '../auth/session';
import { CandidatePage } from '../candidate/CandidatePage';
import { item, me } from './fetchMock';

// Shared by the candidate page tests: a detail fixture, a fake session and a router around the page.

export const detail = {
  candidate: item(),
  signals: [{
    id: 's1', key: 'email:e01', source: 'email', author: 'sam.ortiz', receivedAt: '2026-12-16T09:00:00Z',
    title: 'Card sync stalls', body: 'Line one\n<script>alert(1)</script>', status: 'classified', type: 'incident',
    urgency: 'high', service: 'card-sync', summary: 'Sam Ortiz reports a stall', injection: 'none', injectionRules: ['hidden_text', 'addressed_to_ai'], confidence: 0.9,
    reason: null, model: 'fake-classifier-v1', promptVersion: 's1-classify-v4',
  }],
  relations: [
    { kind: 'duplicate', ref: 'signal:chat:c02', score: 0.82, evidence: 'shares identifier card_sync_timeout' },
    { kind: 'upstream', ref: 'service:ledger', score: null, evidence: null },
  ],
  cost: { inputTokens: 900, outputTokens: 100, usd: null },
  corrections: [{ signalId: 's1', field: 'service', modelValue: 'ledger', correctedValue: 'card-sync', at: '2026-12-17T09:00:00Z' }],
};

export function session(capabilities: AccessDecision[] = me.capabilities): Session {
  return {
    me: { userId: 'local', capabilities },
    loading: false,
    ended: false,
    signIn: async () => {},
    signOut: async () => {},
    can: (name) => capabilities.some((c) => c.capability === name && c.allowed),
  };
}

export function show(value: Session = session()) {
  render(
    <SessionContext.Provider value={value}>
      <MemoryRouter initialEntries={['/candidates/abc']}>
        <Routes><Route path="/candidates/:id" element={<CandidatePage />} /></Routes>
      </MemoryRouter>
    </SessionContext.Provider>,
  );
}
