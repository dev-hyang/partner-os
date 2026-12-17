import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { resetAntiforgery } from '../api/client';
import { SessionContext } from '../auth/session';
import { session } from '../test/candidate';
import { item, mockFetch } from '../test/fetchMock';
import { BatchPage } from './BatchPage';

const first = item({ id: 'c1', title: 'Refund export', version: 3 });
const second = item({ id: 'c2', title: 'Rate limit alert', version: 4 });

function showPage() {
  render(
    <SessionContext.Provider value={session()}>
      <MemoryRouter><BatchPage /></MemoryRouter>
    </SessionContext.Provider>,
  );
}

describe('Batch accept (ADR-0019 §6)', () => {
  beforeEach(() => resetAntiforgery());

  it('accepts only the ticked previewed items, with the preview token, and lists what was skipped', async () => {
    const calls = mockFetch(({ url }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'csrf-1' } };
      if (url.endsWith('/preview')) return { status: 200, body: { items: [first, second], token: 'signed', excluded: { 'injection suspected': 2 } } };
      if (url.endsWith('/batch-accept')) return { status: 200, body: { accepted: [], skipped: [{ id: 'c1', reason: 'changed since the preview' }] } };
      return undefined;
    });
    showPage();

    expect(await screen.findByText('Left out (2)')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('checkbox', { name: /Rate limit alert/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Accept 1 candidate' }));

    expect(await screen.findByText('Accepted 0')).toBeInTheDocument();
    expect(screen.getByText(/changed since the preview/)).toBeInTheDocument();
    expect(calls.find((c) => c.url.endsWith('/batch-accept'))?.body).toEqual({ token: 'signed', items: [{ id: 'c1', version: 3 }] });
  });

  it('says so when nothing qualifies', async () => {
    mockFetch(({ url }) => (url.endsWith('/antiforgery') ? { status: 200, body: { token: 't' } } : { status: 200, body: { items: [], token: 's', excluded: {} } }));
    showPage();

    expect(await screen.findByText('Nothing qualifies right now.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Accept 0 candidates' })).toBeDisabled();
  });
});
