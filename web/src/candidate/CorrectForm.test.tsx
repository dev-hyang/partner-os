import { fireEvent, screen } from '@testing-library/react';
import { resetAntiforgery } from '../api/client';
import { detail, show } from '../test/candidate';
import { mockFetch } from '../test/fetchMock';

describe('Correct (ADR-0019 §5)', () => {
  beforeEach(() => resetAntiforgery());

  it('shows earlier corrections and sends a new one with the version', async () => {
    const calls = mockFetch(({ url, method }) => {
      if (url.endsWith('/antiforgery')) return { status: 200, body: { token: 'csrf-1' } };
      if (method === 'POST') return { status: 200, body: { id: 'abc', state: 'open', version: 8, created: null } };
      return { status: 200, body: detail };
    });
    show();

    expect(await screen.findByText(/Corrected service: ledger →/)).toBeInTheDocument();
    const save = screen.getByRole('button', { name: 'Save correction' });
    expect(save).toBeDisabled();
    fireEvent.change(screen.getByLabelText('Correct value'), { target: { value: 'critical' } });
    fireEvent.click(save);

    expect(await screen.findByText('Corrected urgency to critical.')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'POST')?.body).toEqual({ version: 7, signalId: 's1', field: 'urgency', value: 'critical' });
  });

  it('accepts only a service code for the service field', async () => {
    mockFetch(() => ({ status: 200, body: detail }));
    show();

    fireEvent.change(await screen.findByLabelText('Field'), { target: { value: 'service' } });
    fireEvent.change(screen.getByLabelText(/Correct service code/), { target: { value: 'Card Sync' } });

    expect(screen.getByRole('button', { name: 'Save correction' })).toBeDisabled();
  });
});
