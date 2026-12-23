import { render, screen, waitFor } from '@testing-library/react';
import { mockFetch } from '../test/fetchMock';
import { InstanceBanner } from './InstanceBanner';

describe('instance banner (ADR-0011 §5)', () => {
  it.each([
    ['demo', 200, /synthetic data only/],
    ['work', 503, /real data/],
  ])('names the %s instance, also when health answers %i', async (name, status, text) => {
    mockFetch(() => ({ status, body: {}, headers: { 'X-PartnerOs-Instance': name } }));
    render(<InstanceBanner />);

    expect(await screen.findByRole('note', { name: 'Instance' })).toHaveTextContent(text);
  });

  it('shows nothing when the instance is unknown', async () => {
    const calls = mockFetch(() => ({ status: 200, body: {} }));
    render(<InstanceBanner />);

    await waitFor(() => expect(calls).toHaveLength(1));
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });
});
