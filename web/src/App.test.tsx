import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from './App';
import { item, me, mockFetch } from './test/fetchMock';

/** A signed-in browser whose account disappears (a demo reset) when `lost()` turns true. */
function mockSession(lost: () => boolean) {
  return mockFetch(({ url }) => {
    if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'tok' } };
    if (lost()) return { status: 401 };
    if (url.endsWith('/me/capabilities')) return { status: 200, body: me };
    if (url.startsWith('/api/v1/candidates')) return { status: 200, body: { items: [item()], nextCursor: null } };
    return undefined;
  });
}

describe('sign-in', () => {
  it('shows the sign-in form without a session, then the queue after signing in', async () => {
    let signedIn = false;
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'tok' } };
      if (url.endsWith('/session') && method === 'POST') {
        signedIn = true;
        return { status: 204 };
      }
      if (url.endsWith('/me/capabilities')) return signedIn ? { status: 200, body: me } : { status: 401, body: { title: 'Sign in first.' } };
      if (url.startsWith('/api/v1/candidates')) return { status: 200, body: { items: [item()], nextCursor: null } };
      return undefined;
    });
    render(<App />);

    await userEvent.type(await screen.findByLabelText('Password'), 'pw');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('heading', { name: 'Review queue' })).toBeInTheDocument();
    expect(screen.getByText('Signed in as local')).toBeInTheDocument();
    const post = calls.find((c) => c.method === 'POST');
    expect(post?.headers['X-CSRF-TOKEN']).toBe('tok');
    expect(post?.body).toEqual({ userId: 'local', password: 'pw' });
  });

  it('says so on a wrong password and clears the field', async () => {
    mockFetch(({ url }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'tok' } };
      if (url.endsWith('/session')) return { status: 401, body: { title: 'Wrong user or password.' } };
      return { status: 401, body: { title: 'Sign in first.' } };
    });
    render(<App />);

    await userEvent.type(await screen.findByLabelText('Password'), 'bad');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Wrong user or password.');
    expect(screen.getByLabelText('Password')).toHaveValue('');
  });

  it('goes to sign-in and says why when the session is gone, instead of showing an empty queue', async () => {
    let lost = false;
    mockSession(() => lost);
    render(<App />);
    await screen.findByText('Signed in as local');

    lost = true;
    await userEvent.selectOptions(screen.getByLabelText('State'), 'accepted');

    expect(await screen.findByRole('alert')).toHaveTextContent('Your session ended. Sign in again.');
    expect(screen.getByLabelText('Password')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Review queue' })).not.toBeInTheDocument();
  });

  it('signs out cleanly when the server has already dropped the session', async () => {
    let lost = false;
    mockSession(() => lost);
    render(<App />);
    await screen.findByText('Signed in as local');

    lost = true;
    await userEvent.click(screen.getByRole('button', { name: 'Sign out' }));

    expect(await screen.findByLabelText('Password')).toBeInTheDocument();
    await vi.waitFor(() => expect(screen.queryByRole('alert')).not.toBeInTheDocument());
  });
});
