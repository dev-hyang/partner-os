import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { resetAntiforgery } from '../api/client';
import type { AccessDecision } from '../api/types';
import { SessionContext } from '../auth/session';
import { session } from '../test/candidate';
import { me, mockFetch } from '../test/fetchMock';
import { SchedulesPage } from './SchedulesPage';

const schedule = {
  id: 's1', name: 'Weekday mornings', cron: '0 8 * * 1-5', timeZone: 'America/Chicago', sources: ['email'],
  lookBackMinutes: 240, catchUpMinutes: 60, enabled: true,
  nextFires: ['2026-12-18T14:00:00Z', '2026-12-21T14:00:00Z', '2026-12-22T14:00:00Z'],
  lastRun: { id: 'r1', status: 'partial', startedAt: '2026-12-17T14:00:00Z' }, updatedBy: 'lead', updatedAt: '2026-12-17T10:00:00Z', revision: 2,
};

const maintainer: AccessDecision[] = [...me.capabilities, { capability: 'settings.edit', allowed: true, reason: null }, { capability: 'scans.run', allowed: true, reason: null }];

function showPage(capabilities: AccessDecision[] = maintainer) {
  render(
    <SessionContext.Provider value={session(capabilities)}>
      <MemoryRouter><SchedulesPage /></MemoryRouter>
    </SessionContext.Provider>,
  );
}

describe('Schedules page (PRD S1 §5.4, US-7)', () => {
  beforeEach(() => resetAntiforgery());

  it('shows the next three fires in the schedule time zone and the last run', async () => {
    mockFetch(({ url }) => (url.endsWith('/schedules') ? { status: 200, body: { schedules: [schedule], sources: ['chat', 'email'] } } : undefined));
    showPage();

    expect(await screen.findByRole('heading', { name: 'Weekday mornings' })).toBeInTheDocument();
    expect(screen.getByText(/Fri, Dec 18, 08:00 CST · Mon, Dec 21, 08:00 CST/)).toBeInTheDocument();
    expect(screen.getByText('partial')).toBeInTheDocument();
  });

  it('saves an edit with the loaded revision and shows the refused field', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'csrf' } };
      if (url.includes('/schedules/next')) return { status: 200, body: { fires: schedule.nextFires } };
      if (method === 'PUT') return { status: 400, body: { title: 'cron: Invalid cron expression: Months field is out of range' } };
      if (url.endsWith('/schedules')) return { status: 200, body: { schedules: [schedule], sources: ['chat', 'email'] } };
      return undefined;
    });
    showPage();

    fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
    fireEvent.change(screen.getByLabelText(/^Cron/), { target: { value: '0 8 * 13 *' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save schedule' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Months field is out of range');
    expect(screen.getByLabelText(/^Cron/)).toHaveAttribute('aria-invalid', 'true');
    const put = calls.find((c) => c.method === 'PUT');
    expect(put?.url).toContain('/schedules/s1');
    expect(put?.body).toMatchObject({ cron: '0 8 * 13 *', revision: 2, timeZone: 'America/Chicago' });
    expect(put?.headers['X-CSRF-TOKEN']).toBe('csrf');
  });

  it('shows editing and scanning disabled with the reason for a viewer', async () => {
    mockFetch(({ url }) => (url.endsWith('/schedules') ? { status: 200, body: { schedules: [schedule], sources: ['email'] } } : undefined));
    showPage([
      { capability: 'queue.view', allowed: true, reason: null },
      { capability: 'settings.edit', allowed: false, reason: 'Requires Maintainer' },
      { capability: 'scans.run', allowed: false, reason: 'Requires Member' },
    ]);

    expect(await screen.findByRole('button', { name: 'Edit' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'New schedule' })).toHaveAccessibleDescription('Editing unavailable: Requires Maintainer.');
    expect(screen.getByRole('button', { name: 'Scan now' })).toHaveAccessibleDescription('Scan now unavailable: Requires Member.');
  });
});
