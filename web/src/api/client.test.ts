import { api, ApiError } from './client';
import { mockFetch } from '../test/fetchMock';

describe('api', () => {
  it('sends the antiforgery token on unsafe calls only', async () => {
    const calls = mockFetch(({ url }) => (url.endsWith('/antiforgery') ? { status: 200, body: { token: 't-1' } } : { status: 204 }));

    await api('/candidates');
    await api('/session', 'DELETE');

    expect(calls[0]?.headers['X-CSRF-TOKEN']).toBeUndefined();
    expect(calls.map((c) => c.url)).toEqual(['/api/v1/candidates', '/api/v1/antiforgery', '/api/v1/session']);
    expect(calls[2]?.headers['X-CSRF-TOKEN']).toBe('t-1');
  });

  it('turns a problem response into an ApiError with its title', async () => {
    mockFetch(() => ({ status: 403, body: { title: 'Requires Member' } }));

    await expect(api('/candidates')).rejects.toEqual(new ApiError(403, 'Requires Member'));
  });
});
