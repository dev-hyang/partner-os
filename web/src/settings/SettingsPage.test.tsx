import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { resetAntiforgery } from '../api/client';
import type { AccessDecision } from '../api/types';
import { SessionContext } from '../auth/session';
import { session } from '../test/candidate';
import { mockFetch } from '../test/fetchMock';
import { SettingsPage } from './SettingsPage';

const general = {
  version: 2, changedBy: 'user:lead', changedAt: '2026-12-22T10:00:00Z', minRetentionDays: 7, maxRetentionDays: 90,
  document: { name: 'Demo', timeZone: 'UTC', workingHours: { start: '09:00', end: '17:00', days: ['mon', 'tue'] }, runRetentionDays: 60 },
};

const version = (n: number, extra = {}) => ({
  version: n, revision: n - 1, changedBy: 'user:lead', changedAt: '2026-12-22T10:00:00Z', restoredFrom: null,
  changes: [{ path: 'schedules[Mornings].cron', before: '0 8 * * *', after: '0 9 * * *' }], ...extra,
});

function capabilities(role: 'owner' | 'maintainer' | 'viewer'): AccessDecision[] {
  const rule = (capability: string, allowed: boolean, needs: string) => ({ capability, allowed, reason: allowed ? null : `Requires ${needs}` });
  return [
    rule('queue.view', true, 'Viewer'), rule('settings.edit', role !== 'viewer', 'Maintainer'),
    rule('policy.edit', role === 'owner', 'Owner'), rule('settings.restore', role === 'owner', 'Owner'),
  ];
}

function show(path: string, role: 'owner' | 'maintainer' | 'viewer' = 'owner') {
  render(
    <SessionContext.Provider value={session(capabilities(role))}>
      <MemoryRouter initialEntries={[path]}><Routes><Route path="/settings/*" element={<SettingsPage />} /></Routes></MemoryRouter>
    </SessionContext.Provider>,
  );
}

const csrf = { status: 200, body: { token: 'csrf' } };

describe('Settings (PRD S1 §5.6, US-9, US-10)', () => {
  beforeEach(() => resetAntiforgery());

  it('saves General with the version it was based on and says what happened', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return csrf;
      if (url.endsWith('/versions')) return { status: 200, body: { versions: [] } };
      return method === 'PUT' ? { status: 204 } : { status: 200, body: general };
    });
    show('/settings/general');

    fireEvent.change(await screen.findByLabelText('Keep run records for (days)'), { target: { value: '30' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByText(/Audited and kept as a new version/)).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ baseVersion: 2, document: { ...general.document, runRetentionDays: 30 } });
  });

  it('loads the latest copy after a conflict', async () => {
    let saved = false;
    mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return csrf;
      if (url.endsWith('/versions')) return { status: 200, body: { versions: [] } };
      if (method === 'PUT') { saved = true; return { status: 409, body: { title: 'stale' } }; }
      return { status: 200, body: saved ? { ...general, version: 3, document: { ...general.document, name: 'Renamed elsewhere' } } : general };
    });
    show('/settings/general');

    fireEvent.click(await screen.findByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This item changed since you opened it. The latest copy is loaded; check it and try again.');
    expect(screen.getByLabelText('Workspace name')).toHaveValue('Renamed elsewhere');
  });

  it('shows a viewer the values, disabled, with the reason as text', async () => {
    const calls = mockFetch(({ url }) => (url.endsWith('/general') ? { status: 200, body: general } : undefined));
    show('/settings/general', 'viewer');

    expect(await screen.findByLabelText('Workspace name')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Save' })).toHaveAccessibleDescription('Editing unavailable: Requires Owner.');
    expect(screen.getByText('History unavailable: Requires Maintainer.')).toBeInTheDocument();
    expect(calls.some((c) => c.url.endsWith('/versions'))).toBe(false);
  });

  it('restores a schedule version after confirming, based on the newest version listed', async () => {
    let restored = false;
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return csrf;
      if (method === 'POST') { restored = true; return { status: 204 }; }
      return { status: 200, body: { versions: [...(restored ? [version(3, { restoredFrom: 1 })] : []), version(2), version(1)] } };
    });
    show('/settings/schedules?revision=0');

    const first = (await screen.findByRole('heading', { name: 'Version 1' })).closest('article') as HTMLElement;
    expect(within(first).getByText('used by the run')).toBeInTheDocument();
    expect(within(first).getByText('Mornings: cron: 0 8 * * * → 0 9 * * *')).toBeInTheDocument();
    fireEvent.click(within(first).getByRole('button', { name: 'Restore version 1' }));
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
    fireEvent.click(within(screen.getByRole('group', { name: 'Restore version 1?' })).getByRole('button', { name: 'Restore version 1' }));

    expect(await screen.findByText(/It is now version 3. Audited; restore version 2 to undo it./)).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')?.body).toEqual({ version: 1, baseVersion: 2 });
  });

  it('lets a maintainer read the history but not restore', async () => {
    mockFetch(() => ({ status: 200, body: { versions: [version(2), version(1)] } }));
    show('/settings/schedules', 'maintainer');

    expect(await screen.findByRole('button', { name: 'Restore version 1' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Restore version 1' })).toHaveAccessibleDescription('Restore unavailable: Requires Owner.');
  });
});
