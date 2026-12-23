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

type TestRole = 'owner' | 'maintainer' | 'member' | 'viewer';

function capabilities(role: TestRole): AccessDecision[] {
  const rule = (capability: string, allowed: boolean, needs: string) => ({ capability, allowed, reason: allowed ? null : `Requires ${needs}` });
  return [
    rule('queue.view', true, 'Viewer'), rule('settings.edit', role === 'owner' || role === 'maintainer', 'Maintainer'),
    rule('policy.edit', role === 'owner', 'Owner'), rule('settings.restore', role === 'owner', 'Owner'),
  ];
}

function show(path: string, role: TestRole = 'owner') {
  return render(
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

  const sources = {
    version: 2,
    sources: [
      { name: 'chat', enabled: false, lastScan: null },
      { name: 'email', enabled: true, lastScan: { runId: 'r1', status: 'succeeded', startedAt: '2026-12-22T10:00:00Z' } },
    ],
  };

  it('turns one source off, based on the version shown, and says when it takes effect', async () => {
    let off = false;
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return csrf;
      if (url.endsWith('/versions')) return { status: 200, body: { versions: [] } };
      if (method === 'PUT') { off = true; return { status: 204 }; }
      return { status: 200, body: off ? { version: 3, sources: sources.sources.map((s) => ({ ...s, enabled: false })) } : sources };
    });
    show('/settings/sources');

    const email = await screen.findByRole('switch', { name: 'Scan email' });
    expect(email).toBeChecked();
    expect(screen.getByRole('switch', { name: 'Scan chat' })).not.toBeChecked();
    fireEvent.click(email);

    expect(await screen.findByText(/Scans skip it from the next one on/)).toBeInTheDocument();
    expect(screen.getByRole('switch', { name: 'Scan email' })).not.toBeChecked();
    expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ baseVersion: 2, document: { sources: [{ id: 'email', enabled: false }] } });
  });

  it('loads the latest switches after a conflict', async () => {
    mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return csrf;
      if (url.endsWith('/versions')) return { status: 200, body: { versions: [] } };
      return method === 'PUT' ? { status: 409, body: { title: 'stale' } } : { status: 200, body: sources };
    });
    show('/settings/sources');

    fireEvent.click(await screen.findByRole('switch', { name: 'Scan email' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This item changed since you opened it.');
  });

  it('lets a maintainer switch a source but not restore a version', async () => {
    mockFetch(({ url }) => ({ status: 200, body: url.endsWith('/versions') ? { versions: [version(2), version(1)] } : sources }));
    show('/settings/sources', 'maintainer');

    expect(await screen.findByRole('switch', { name: 'Scan email' })).toBeEnabled();
    expect(await screen.findByRole('button', { name: 'Restore version 1' })).toHaveAccessibleDescription('Restore unavailable: Requires Owner.');
  });

  it('shows a member the sources without letting them switch one', async () => {
    mockFetch(() => ({ status: 200, body: sources }));
    show('/settings/sources', 'member');

    const email = await screen.findByRole('switch', { name: 'Scan email' });
    expect(email).toBeDisabled();
    expect(email).toHaveAccessibleDescription('Changing sources unavailable: Requires Maintainer.');
  });

  it('shows members, agents and policy without any control', async () => {
    const setup = {
      model: 'small-model', promptVersion: 'v5', secondOpinion: 'check', redactionEnabled: true,
      batchAccept: [{ model: 'other-model', from: 0.9 }, { model: 'small-model', from: null }],
    };
    mockFetch(({ url }) => ({
      status: 200, body: url.endsWith('/members') ? { members: [{ userId: 'local', role: 'Owner', joinedAt: '2026-12-01T10:00:00Z' }] } : setup,
    }));

    const { unmount } = show('/settings/members');
    expect(await screen.findByRole('heading', { name: 'local' })).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    unmount();
    const agents = show('/settings/agents');
    expect(await screen.findByText('small-model')).toBeInTheDocument();
    expect(screen.getByText(/^Check:/)).toBeInTheDocument();
    agents.unmount();
    show('/settings/policy');
    expect(await screen.findByText(/If redaction fails, the signal is not sent/)).toBeInTheDocument();
    expect(screen.getByText('small-model (in use)').nextElementSibling).toHaveTextContent('Off: no reliable threshold measured');
    expect(screen.getByText('other-model').nextElementSibling).toHaveTextContent('On from 90% confidence');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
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
