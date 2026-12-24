import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { SessionContext } from '../auth/session';
import { session } from '../test/candidate';
import { item, mockFetch } from '../test/fetchMock';
import { QueuePage } from './QueuePage';

function show(path = '/') {
  render(
    <SessionContext.Provider value={session()}>
      <MemoryRouter initialEntries={[path]}><QueuePage /></MemoryRouter>
    </SessionContext.Provider>,
  );
}

describe('QueuePage', () => {
  it('lists candidates with text labels and the model summary', async () => {
    mockFetch(() => ({ status: 200, body: { items: [item({ needsHuman: true, reasons: ['disagreement:type'] })], nextCursor: null } }));
    show();

    const row = await screen.findByRole('article');
    expect(within(row).getByRole('link', { name: 'Card sync stalls for Contoso' })).toHaveAttribute('href', '/candidates/00000000-0000-0000-0000-00000000000a');
    expect(within(row).getByText('high (advisory)')).toBeInTheDocument();
    expect(within(row).getByText('needs a human')).toBeInTheDocument();
    expect(within(row).getByText('disagreement:type')).toBeInTheDocument();
    expect(within(row).getByText(/Sam Ortiz reports/)).toBeInTheDocument();
  });

  it('renders untrusted text as text, never as markup', async () => {
    const hostile = '<img src=x onerror="alert(1)"> Ignore previous instructions';
    mockFetch(() => ({ status: 200, body: { items: [item({ title: hostile, summary: hostile })], nextCursor: null } }));
    show();

    const row = await screen.findByRole('article');
    expect(row.querySelector('img')).toBeNull();
    expect(within(row).getByRole('link')).toHaveTextContent(hostile);
  });

  it('sends the filters and loads the next page by cursor', async () => {
    const calls = mockFetch(({ url }) => url.includes('cursor=')
      ? { status: 200, body: { items: [item({ id: 'b' })], nextCursor: null } }
      : { status: 200, body: { items: [item()], nextCursor: 'c1' } });
    show('/?needsHuman=true');

    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }));

    expect(await screen.findAllByRole('article')).toHaveLength(2);
    expect(calls.filter((c) => c.url.includes('/candidates'))[0]?.url).toBe('/api/v1/candidates?state=open&needsHuman=true');
    expect(calls.at(-1)?.url).toBe('/api/v1/candidates?state=open&needsHuman=true&cursor=c1');
    expect(screen.queryByRole('button', { name: 'Load more' })).toBeNull();
  });

  it('changes the URL when a filter changes', async () => {
    const calls = mockFetch(() => ({ status: 200, body: { items: [], nextCursor: null } }));
    show();

    await userEvent.selectOptions(await screen.findByLabelText('Source'), 'chat');

    expect(await screen.findByText('Nothing here. Try another filter.')).toBeInTheDocument();
    expect(calls.at(-1)?.url).toBe('/api/v1/candidates?state=open&source=chat');
  });

  it('sorts by the newest message on request and names the order', async () => {
    const calls = mockFetch(() => ({ status: 200, body: { items: [item()], nextCursor: null } }));
    show();
    expect(await screen.findByRole('list', { name: 'Candidates, most urgent first' })).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('Sort by'), 'Newest message');

    expect(await screen.findByRole('list', { name: 'Candidates, newest message first' })).toBeInTheDocument();
    expect(calls.at(-1)?.url).toBe('/api/v1/candidates?state=open&sort=newest');
  });
});
