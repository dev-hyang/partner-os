import { fireEvent, screen, waitFor } from '@testing-library/react';
import { resetAntiforgery } from '../api/client';
import { detail, session, show } from '../test/candidate';
import { mockFetch } from '../test/fetchMock';

const token = { status: 200, body: { token: 'csrf-1' } };

describe('Candidate actions (ADR-0019 §3)', () => {
  beforeEach(() => resetAntiforgery());

  it('accept sends the version with the antiforgery header and reloads the item', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return token;
      if (method === 'POST') return { status: 200, body: { id: 'abc', state: 'accepted', version: 8, created: null } };
      return { status: 200, body: detail };
    });
    show();

    fireEvent.click(await screen.findByRole('button', { name: 'Accept' }));

    expect(await screen.findByText('Accepted.')).toBeInTheDocument();
    const post = calls.find((c) => c.method === 'POST');
    expect(post?.url).toBe('/api/v1/candidates/abc/accept');
    expect(post?.body).toEqual({ version: 7 });
    expect(post?.headers['X-CSRF-TOKEN']).toBe('csrf-1');
    await waitFor(() => expect(calls.filter((c) => c.url.endsWith('/candidates/abc')).length).toBe(2));
  });

  it('a stale version says so and reloads', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return token;
      if (method === 'POST') return { status: 409, body: { title: 'This candidate changed since you loaded it. Reload it and try again.' } };
      return { status: 200, body: detail };
    });
    show();

    fireEvent.click(await screen.findByRole('button', { name: 'Accept' }));

    expect(await screen.findByText(/It has been reloaded/)).toBeInTheDocument();
    await waitFor(() => expect(calls.filter((c) => c.url.endsWith('/candidates/abc')).length).toBe(2));
  });

  it('dismiss needs a reason before it can be sent', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return token;
      if (method === 'POST') return { status: 200, body: { id: 'abc', state: 'dismissed', version: 8, created: null } };
      return { status: 200, body: detail };
    });
    show();

    fireEvent.click(await screen.findByRole('button', { name: 'Dismiss…' }));
    const send = screen.getByRole('button', { name: 'Dismiss' });
    expect(send).toBeDisabled();
    fireEvent.change(screen.getByLabelText('Why dismiss it? (required)'), { target: { value: 'Not our service' } });
    fireEvent.click(send);

    expect(await screen.findByText('Dismissed.')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')?.body).toEqual({ version: 7, reason: 'Not our service' });
  });

  it('without queue.act the actions are disabled and the reason is shown', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    const viewer = [{ capability: 'queue.view', allowed: true, reason: null }, { capability: 'queue.act', allowed: false, reason: 'Requires Member' }];
    show(session(viewer));

    expect(await screen.findByText('Actions unavailable: Requires Member.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Accept' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Merge into…' })).toBeDisabled();
  });
});
