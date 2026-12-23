import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import type { AuditItem } from '../api/settings';
import { mockFetch } from '../test/fetchMock';
import { SettingsPage } from './SettingsPage';

const row = (id: string, extra: Partial<AuditItem> = {}): AuditItem => ({
  id, at: '2026-12-23T10:00:00Z', actor: 'user:lead', action: 'candidate.accept', target: `candidate:${id}`, decision: 'allow',
  before: { state: 'open' }, after: { state: 'accepted' }, ...extra,
});

const show = (tab: string) => render(
  <MemoryRouter initialEntries={[`/settings/${tab}`]}><Routes><Route path="/settings/*" element={<SettingsPage />} /></Routes></MemoryRouter>,
);

describe('Audit, Classification and Catalog tabs (CR-011)', () => {
  it('lists rows with stored values as plain text and loads the next page', async () => {
    const calls = mockFetch(({ url }) => ({
      status: 200,
      body: url.includes('cursor=')
        ? { scope: 'all', next: null, items: [row('c', { actor: 'system', action: 'runs.purge', before: null, after: null })] }
        : {
          scope: 'all', next: '1_a', items: [
            row('a', { after: { state: '<b>[PERSON_1]</b>' } }),
            row('b', { action: 'access.denied', decision: 'deny', before: null, after: { reason: 'Requires Maintainer' } }),
          ],
        },
    }));
    show('audit');

    const first = (await screen.findByRole('heading', { name: 'candidate.accept allowed' })).closest('article') as HTMLElement;
    expect(within(first).getByText('state: open → <b>[PERSON_1]</b>')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'access.denied refused' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Load more' }));

    expect(await screen.findByRole('heading', { name: 'runs.purge allowed' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('3 shown');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    expect(calls.at(-1)?.url).toContain('cursor=1_a');
  });

  it('says so when only own actions are listed', async () => {
    mockFetch(() => ({ status: 200, body: { scope: 'own', next: null, items: [] } }));
    show('audit');

    expect(await screen.findByText(/You see your own actions/)).toBeInTheDocument();
    expect(screen.getByText('Nothing recorded yet.')).toBeInTheDocument();
  });

  it('shows labels, thresholds and services without any edit control', async () => {
    mockFetch(({ url }) => ({
      status: 200,
      body: url.endsWith('/catalog')
        ? { services: [{ id: 'order-api', summary: 'Orders', contracts: ['REST /orders'], upstream: [], downstream: ['billing'] }] }
        : { model: 'small', classification: { types: ['bug', 'noise'], urgencies: ['none', 'high'], needsHumanBelow: 0.7, duplicateFrom: 0.6 } },
    }));
    const { unmount } = show('classification');
    expect(await screen.findByText('Below 70% confidence, for small')).toBeInTheDocument();
    expect(screen.getByText('bug, noise')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    unmount();

    show('catalog');
    const service = (await screen.findByRole('heading', { name: 'order-api' })).closest('article') as HTMLElement;
    expect(within(service).getByText('Upstream').nextElementSibling).toHaveTextContent('none');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });
});
