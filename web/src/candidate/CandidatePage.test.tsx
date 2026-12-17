import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { item, mockFetch } from '../test/fetchMock';
import { CandidatePage } from './CandidatePage';

const detail = {
  candidate: item(),
  signals: [{
    id: 's1', key: 'email:e01', source: 'email', author: 'sam.ortiz', receivedAt: '2026-12-16T09:00:00Z',
    title: 'Card sync stalls', body: 'Line one\n<script>alert(1)</script>', status: 'classified', type: 'incident',
    urgency: 'high', service: 'card-sync', summary: 'Sam Ortiz reports a stall', injection: 'none', confidence: 0.9,
    reason: null, model: 'fake-classifier-v1', promptVersion: 's1-classify-v4',
  }],
  relations: [
    { kind: 'duplicate', ref: 'signal:chat:c02', score: 0.82, evidence: 'shares identifier card_sync_timeout' },
    { kind: 'upstream', ref: 'service:ledger', score: null, evidence: null },
  ],
  cost: { inputTokens: 900, outputTokens: 100, usd: null },
};

function show() {
  render(
    <MemoryRouter initialEntries={['/candidates/abc']}>
      <Routes><Route path="/candidates/:id" element={<CandidatePage />} /></Routes>
    </MemoryRouter>,
  );
}

describe('CandidatePage', () => {
  it('shows signals, relations grouped by kind, and cost', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    expect(await screen.findByRole('heading', { level: 1, name: 'Card sync stalls for Contoso' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Signals (1)' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Possible duplicates' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Depends on (upstream)' })).toBeInTheDocument();
    expect(screen.getByText(/shares identifier card_sync_timeout/)).toBeInTheDocument();
    expect(screen.getByText(/1000 tokens/)).toBeInTheDocument();
  });

  it('keeps a script in the body inert', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    await screen.findByText('Original text');
    expect(document.querySelector('script')).toBeNull();
    expect(screen.getByText(/<script>alert\(1\)<\/script>/)).toBeInTheDocument();
  });

  it('shows the problem title on a 404', async () => {
    mockFetch(() => ({ status: 404, body: { title: 'No such candidate.' } }));
    show();

    expect(await screen.findByRole('alert')).toHaveTextContent('No such candidate.');
  });
});
