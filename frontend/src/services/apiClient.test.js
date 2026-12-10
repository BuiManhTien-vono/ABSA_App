import { describe, it, expect, beforeEach, vi } from 'vitest';
import apiClient from './apiClient';

const json = (status, body = {}) => ({ ok: status < 400, status, json: async () => body });
const REFRESH = '/api/v1/auth/refresh-token';

function mockServer({ refreshStatus = 200 } = {}) {
  return vi.fn(async (url, opts) => {
    if (url.endsWith(REFRESH)) {
      return refreshStatus === 200
        ? json(200, { access_token: 'new', refresh_token: 'rt2', user: { id: 1 } })
        : json(refreshStatus);
    }
    const auth = opts.headers.Authorization;
    return auth === 'Bearer new' ? json(200, { ok: true }) : json(401);
  });
}

describe('apiClient auto refresh', () => {
  beforeEach(() => {
    localStorage.clear();
    localStorage.setItem('absa_token', 'old');
    localStorage.setItem('absa_refresh_token', 'rt1');
    delete window.location;
    window.location = { href: '', search: '' };
  });

  it('refreshes and retries on 401', async () => {
    global.fetch = mockServer();
    await expect(apiClient.get('/api/v1/x')).resolves.toEqual({ ok: true });
    expect(localStorage.getItem('absa_token')).toBe('new');
    expect(window.location.href).toBe('');
  });

  it('5 parallel 401s trigger exactly one refresh', async () => {
    global.fetch = mockServer();
    const res = await Promise.all([1, 2, 3, 4, 5].map((i) => apiClient.get(`/api/v1/x${i}`)));
    expect(res).toHaveLength(5);
    const refreshCalls = global.fetch.mock.calls.filter(([u]) => u.endsWith(REFRESH));
    expect(refreshCalls).toHaveLength(1);
  });

  it('clears auth and redirects when refresh fails', async () => {
    global.fetch = mockServer({ refreshStatus: 401 });
    await expect(apiClient.get('/api/v1/x')).rejects.toThrow();
    expect(localStorage.getItem('absa_token')).toBeNull();
    expect(localStorage.getItem('absa_refresh_token')).toBeNull();
    expect(window.location.href).toBe('/login?reason=expired');
  });

  it('does not refresh for login 401', async () => {
    global.fetch = vi.fn(async () => json(401, { detail: 'Sai mật khẩu' }));
    await expect(apiClient.post('/api/v1/auth/login', {})).rejects.toThrow('Sai mật khẩu');
    expect(global.fetch).toHaveBeenCalledTimes(1);
  });

  it('does not loop when retry still returns 401', async () => {
    global.fetch = vi.fn(async (url) =>
      url.endsWith(REFRESH)
        ? json(200, { access_token: 'new', refresh_token: 'rt2' })
        : json(401));
    await expect(apiClient.get('/api/v1/x')).rejects.toThrow();
    expect(window.location.href).toBe('/login?reason=expired');
  });
});
