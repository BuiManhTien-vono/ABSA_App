import { describe, it, expect, beforeEach, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import apiClient from '../../../../src/services/apiClient';
import ErrorBoundary from '../../../../src/components/common/ErrorBoundary';
import App from '../../../../src/App';

describe('Reporting & Platform Resilience - ApiClient, RequireRole & ErrorBoundary', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    sessionStorage.clear();
    apiClient.refreshPromise = null;
  });

  it('[TC-FE-REP-07] apiClient deduplicates concurrent 401 token refreshes (Single-flight)', async () => {
    localStorage.setItem('absa_token', 'expired-token');
    localStorage.setItem('absa_refresh_token', 'valid-refresh');

    let refreshCallCount = 0;
    let firstAttempt = true;

    globalThis.fetch = vi.fn(async (url) => {
      if (String(url).includes('/api/v1/auth/refresh-token')) {
        refreshCallCount++;
        return {
          ok: true,
          status: 200,
          json: async () => ({ access_token: 'fresh-token', refresh_token: 'fresh-refresh' }),
        };
      }
      if (firstAttempt) {
        firstAttempt = false;
        return { ok: false, status: 401, json: async () => ({ message: 'Unauthorized' }) };
      }
      return { ok: true, status: 200, json: async () => ({ ok: true }) };
    });

    const [r1, r2] = await Promise.all([
      apiClient.get('/api/v1/dashboard/kpi'),
      apiClient.get('/api/v1/stores'),
    ]);

    expect(refreshCallCount).toBe(1);
    expect(r1).toEqual({ ok: true });
    expect(r2).toEqual({ ok: true });
    expect(localStorage.getItem('absa_token')).toBe('fresh-token');
  });

  it('[TC-FE-REP-08] apiClient.patch sends PATCH with Bearer token and handles 204 No Content', async () => {
    localStorage.setItem('absa_token', 'jwt-abc-123');
    globalThis.fetch = vi.fn(async () => ({
      ok: true,
      status: 204,
      json: async () => null,
    }));

    const result = await apiClient.patch('/api/v1/tenants/t-1/status', { is_active: false });
    expect(result).toBeNull();
    expect(globalThis.fetch).toHaveBeenCalledWith(
      expect.stringContaining('/api/v1/tenants/t-1/status'),
      expect.objectContaining({
        method: 'PATCH',
        headers: expect.objectContaining({ Authorization: 'Bearer jwt-abc-123' }),
      })
    );
  });

  it('[TC-FE-REP-09] RequireRole renders 403 ForbiddenPage when ADMIN visits /tenants or CSKH_STAFF visits /audit-logs', async () => {
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({
        id: 'u-admin',
        email: 'admin@higen.vn',
        fullName: 'Admin',
        role: 'ADMIN',
      }),
    });

    localStorage.setItem('absa_token', 'jwt-admin');
    localStorage.setItem('absa_user', JSON.stringify({ id: 'u-admin', email: 'admin@higen.vn', role: 'ADMIN' }));
    window.history.pushState({}, '', '/tenants');

    const { unmount } = render(<App />);

    expect(await screen.findByTestId('forbidden-page')).toBeInTheDocument();
    expect(screen.getByText(/403 FORBIDDEN/i)).toBeInTheDocument();
    unmount();

    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({
        id: 'u-staff',
        email: 'cskh@higen.vn',
        fullName: 'CSKH',
        role: 'CSKH_STAFF',
      }),
    });

    localStorage.setItem('absa_token', 'jwt-staff');
    localStorage.setItem('absa_user', JSON.stringify({ id: 'u-staff', email: 'cskh@higen.vn', role: 'CSKH_STAFF' }));
    window.history.pushState({}, '', '/audit-logs');

    render(<App />);
    expect(await screen.findByTestId('forbidden-page')).toBeInTheDocument();
  });

  it('[TC-FE-REP-10] ErrorBoundary catches descendant render error and renders fallback UI', () => {
    const consoleSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    function BrokenComponent() {
      throw new Error('Crash test boom');
    }

    render(
      <ErrorBoundary>
        <BrokenComponent />
      </ErrorBoundary>
    );

    expect(screen.getByTestId('error-boundary-fallback')).toBeInTheDocument();
    expect(screen.getByText(/Đã xảy ra lỗi hiển thị không mong muốn/i)).toBeInTheDocument();
    consoleSpy.mockRestore();
  });
});

