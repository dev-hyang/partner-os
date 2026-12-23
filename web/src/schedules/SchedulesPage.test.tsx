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
    mockFetch(({ url }) => (url.endsWith('/schedules') ? { status: 200, body: { schedules: [schedule], sources: ['chat', 'email'], paused: null } } : undefined));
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
      if (url.endsWith('/schedules')) return { status: 200, body: { schedules: [schedule], sources: ['chat', 'email'], paused: null } };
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
    mockFetch(({ url }) => (url.endsWith('/schedules') ? { status: 200, body: { schedules: [schedule], sources: ['email'], paused: null } } : undefined));
    showPage([
      { capability: 'queue.view', allowed: true, reason: null },
      { capability: 'settings.edit', allowed: false, reason: 'Requires Maintainer' },
      { capability: 'scans.run', allowed: false, reason: 'Requires Member' },
    ]);

    expect(await screen.findByRole('button', { name: 'Edit' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'New schedule' })).toHaveAccessibleDescription('Editing unavailable: Requires Maintainer.');
    expect(screen.getByRole('button', { name: 'Scan now' })).toHaveAccessibleDescription('Scan now unavailable: Requires Member.');
  });

  it('reopens the form on the newer copy after a conflict', async () => {
    let saved = false;
    mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'csrf' } };
      if (url.includes('/schedules/next')) return { status: 200, body: { fires: [] } };
      if (method === 'PUT') { saved = true; return { status: 409, body: { title: 'stale' } }; }
      return { status: 200, body: { schedules: [saved ? { ...schedule, name: 'Renamed elsewhere', revision: 3 } : schedule], sources: ['email'], paused: null } };
    });
    showPage();

    fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save schedule' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The latest copy is loaded; check it and try again.');
    expect(screen.getByLabelText('Name')).toHaveValue('Renamed elsewhere');
  });

  it('shows who paused everything and resumes', async () => {
    let paused = true;
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'csrf' } };
      if (method === 'POST') { paused = false; return { status: 200, body: { paused: false } }; }
      return { status: 200, body: { schedules: [{ ...schedule, nextFires: [] }], sources: ['email'], paused: paused ? { at: '2026-12-23T09:00:00Z', by: 'lead' } : null } };
    });
    showPage();

    expect(await screen.findByText(/by lead. Nothing runs on its own/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pause all' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Resume all' }));

    expect(await screen.findByText('Schedules resumed.')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')?.url).toContain('/schedules/resume-all');
    expect(screen.getByRole('button', { name: 'Pause all' })).toBeEnabled();
  });
});
