import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { resetAntiforgery } from '../api/client';
import type { AccessDecision } from '../api/types';
import { SessionContext } from '../auth/session';
import { session } from '../test/candidate';
import { me, mockFetch } from '../test/fetchMock';
import { RunBanner } from './RunBanner';
import { RunPage } from './RunPage';

const run = {
  id: 'r1', trigger: 'schedule:s1', scheduleName: 'Weekday mornings', status: 'partial', reason: null,
  startedAt: '2026-12-17T14:00:00Z', endedAt: '2026-12-17T14:01:05Z', sources: ['chat', 'email'], tokens: 1200, costUsd: 0.0042,
  errors: 1, needsAcknowledgement: true, acknowledgedAt: null, retryOf: null, scheduledFor: '2026-12-17T14:00:00Z',
};
const detail = {
  run,
  sources: [
    { source: 'chat', status: 'failed', cursorBefore: null, cursorAfter: null, fetched: 0, filtered: 0, new: 0, duplicates: 0, needsHuman: 0, retries: 3, error: 'HttpRequestException: connection refused' },
    { source: 'email', status: 'succeeded', cursorBefore: '10', cursorAfter: '24', fetched: 14, filtered: 2, new: 11, duplicates: 1, needsHuman: 3, retries: 0, error: null },
  ],
  events: [{ at: '2026-12-17T14:00:30Z', level: 'error', step: 'poll', source: 'chat', message: 'Source failed after 3 retries: HttpRequestException', traceId: 'abc123' }],
  canRetry: true,
  canCancel: false,
};
const member: AccessDecision[] = [...me.capabilities, { capability: 'scans.run', allowed: true, reason: null }];

describe('Run log (PRD S1 §5.4, US-8)', () => {
  beforeEach(() => resetAntiforgery());

  it('shows per-source counts, the error and the timeline, and retries the run', async () => {
    const calls = mockFetch(({ url }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 't' } };
      if (url.endsWith('/runs/r1')) return { status: 200, body: detail };
      if (url.endsWith('/retry')) return { status: 202, body: { queued: true } };
      return undefined;
    });
    render(
      <SessionContext.Provider value={session(member)}>
        <MemoryRouter initialEntries={['/runs/r1']}><Routes><Route path="/runs/:id" element={<RunPage />} /></Routes></MemoryRouter>
      </SessionContext.Provider>,
    );

    expect(await screen.findByText('schedule: Weekday mornings')).toBeInTheDocument();
    expect(screen.getByText('HttpRequestException: connection refused')).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /email succeeded 14 2 11 1 3 0/ })).toBeInTheDocument();
    expect(screen.getByText('Source failed after 3 retries: HttpRequestException')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancel run' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    expect(await screen.findByText(/Retry queued/)).toHaveFocus();
    expect(calls.some((c) => c.method === 'POST' && c.url.endsWith('/runs/r1/retry'))).toBe(true);
  });

  it('banners an unacknowledged run on the queue page until acknowledged', async () => {
    let acknowledged = false;
    mockFetch(({ url }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 't' } };
      if (url.endsWith('/acknowledge')) { acknowledged = true; return { status: 200, body: {} }; }
      if (url.endsWith('/runs/banner')) return { status: 200, body: acknowledged ? { count: 0, latest: null, missedExports: [] } : { count: 2, latest: run, missedExports: [] } };
      return undefined;
    });
    render(<SessionContext.Provider value={session(member)}><MemoryRouter><RunBanner /></MemoryRouter></SessionContext.Provider>);

    expect(await screen.findByRole('alert')).toHaveTextContent('2 scans did not finish cleanly. Latest: partial');
    fireEvent.click(screen.getByRole('button', { name: 'Acknowledge latest' }));
    await screen.findByText((_, el) => el?.tagName === 'BODY' && !el.textContent?.includes('did not finish'));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('warns when the export of a source stopped, with nothing to acknowledge', async () => {
    const missedExports = [{ source: 'chat', lastExportAt: null }, { source: 'email', lastExportAt: '2026-12-14T09:00:00Z' }];
    mockFetch(({ url }) => (url.endsWith('/runs/banner') ? { status: 200, body: { count: 0, latest: null, missedExports } } : undefined));
    render(<SessionContext.Provider value={session(member)}><MemoryRouter><RunBanner /></MemoryRouter></SessionContext.Provider>);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('chat (never exported), email (last');
    expect(alert).toHaveTextContent('Check that the export task ran');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('says a run removed by retention is gone instead of a bare Not Found', async () => {
    mockFetch(({ url }) => (url.endsWith('/runs/old') ? { status: 404, body: { title: 'Not Found', status: 404 } } : undefined));
    render(
      <SessionContext.Provider value={session(member)}>
        <MemoryRouter initialEntries={['/runs/old']}><Routes><Route path="/runs/:id" element={<RunPage />} /></Routes></MemoryRouter>
      </SessionContext.Provider>,
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('no longer in the log');
    expect(screen.getByRole('link', { name: '← Run log' })).toHaveAttribute('href', '/runs');
  });
});
