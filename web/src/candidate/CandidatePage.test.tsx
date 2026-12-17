import { screen } from '@testing-library/react';
import { detail, show } from '../test/candidate';
import { mockFetch } from '../test/fetchMock';

describe('CandidatePage', () => {
  it('shows signals, relations grouped by kind, and cost', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    expect(await screen.findByRole('heading', { level: 1, name: 'Card sync stalls for Contoso' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Signals (1)' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Possible duplicates' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Depends on (upstream)' })).toBeInTheDocument();
    expect(screen.getByText(/shares identifier card_sync_timeout/)).toBeInTheDocument();
    expect(screen.getByText(/1000 tokens/)).toBeInTheDocument();
  });

  it('names the injection rules that fired, in words', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    expect(await screen.findByText('Injection (rules)')).toBeInTheDocument();
    expect(screen.getByText('hidden or invisible text, addressed to an AI')).toBeInTheDocument();
    expect(screen.queryByText('Injection (model)')).toBeNull();
  });

  it('keeps a script in the body inert', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    await screen.findByText('Original text');
    expect(document.querySelector('script')).toBeNull();
    expect(screen.getByText(/<script>alert\(1\)<\/script>/)).toBeInTheDocument();
  });

  it('shows the problem title on a 404', async () => {
    mockFetch(() => ({ status: 404, body: { title: 'No such candidate.' } }));
    show();

    expect(await screen.findByRole('alert')).toHaveTextContent('No such candidate.');
  });
});
