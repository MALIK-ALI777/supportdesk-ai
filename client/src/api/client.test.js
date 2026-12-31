import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiRequest, getAccessToken, storeSession } from './client.js';

const session = (token) => ({
  accessToken: `access-${token}`,
  refreshToken: `refresh-${token}`,
  user: { id: 1, role: 'Agent' },
});

const reply = (status, body) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });

beforeEach(() => {
  const data = new Map();
  vi.stubGlobal('localStorage', {
    getItem: (key) => data.get(key) ?? null,
    setItem: (key, value) => data.set(key, String(value)),
    removeItem: (key) => data.delete(key),
  });
  storeSession(session('old'));
});

afterEach(() => vi.unstubAllGlobals());

// A server where only the newest access token works.
function fakeServer({ refreshStatus = 200 } = {}) {
  const fetch = vi.fn(async (url, options) => {
    if (url.endsWith('/api/auth/refresh')) {
      return refreshStatus === 200
        ? reply(200, session('new'))
        : reply(refreshStatus, { message: 'Expired.' });
    }
    return options.headers.Authorization === 'Bearer access-new'
      ? reply(200, { ok: true })
      : reply(401, {});
  });
  vi.stubGlobal('fetch', fetch);
  return fetch;
}

const refreshCalls = (fetch) =>
  fetch.mock.calls.filter(([url]) => url.endsWith('/api/auth/refresh')).length;

describe('apiRequest', () => {
  it('refreshes once when several requests expire together', async () => {
    const fetch = fakeServer();

    const results = await Promise.all([apiRequest('/a'), apiRequest('/b'), apiRequest('/c')]);

    expect(results).toEqual([{ ok: true }, { ok: true }, { ok: true }]);
    // Two refreshes would look like token reuse and end the session.
    expect(refreshCalls(fetch)).toBe(1);
    expect(getAccessToken()).toBe('access-new');
  });

  it('clears the session when the refresh token is no longer valid', async () => {
    fakeServer({ refreshStatus: 401 });

    await expect(apiRequest('/a')).rejects.toMatchObject({ status: 401 });
    expect(getAccessToken()).toBeNull();
  });

  it('shows the validation messages sent by the API', async () => {
    vi.stubGlobal('fetch', async () =>
      reply(400, { errors: { Title: ['Title is required.'] } }),
    );

    await expect(apiRequest('/a')).rejects.toThrow('Title is required.');
  });
});
