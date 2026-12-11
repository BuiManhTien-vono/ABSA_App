import React from 'react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import KeywordCloudWidget from '../../../src/components/KeywordCloudWidget';
import TicketsPage from '../../../src/pages/TicketsPage';
import App from '../../../src/App';
import notificationService from '../../../src/services/notificationService';
import apiClient from '../../../src/services/apiClient';

describe('HC-05..HC-08 Frontend Roadmap Integration', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  it('KeywordCloudWidget fetches keywords and navigates to /reviews?keyword=... on click', async () => {
    localStorage.setItem('absa_token', 'valid-token');
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => [
        { keyword: 'bung chỉ', occurrence_count: 14, avg_weight: 1.42, negative_ratio: 0.93, dominant_sentiment: 'NEG' },
        { keyword: 'móp hộp', occurrence_count: 8, avg_weight: 1.30, negative_ratio: 1.0, dominant_sentiment: 'NEG' },
      ],
    });

    render(
      <MemoryRouter initialEntries={['/overview']}>
        <Routes>
          <Route path="/overview" element={<KeywordCloudWidget />} />
          <Route path="/reviews" element={<div>Review Feed Filtered</div>} />
        </Routes>
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(screen.getByText('bung chỉ')).toBeTruthy();
      expect(screen.getByText('móp hộp')).toBeTruthy();
    });

    fireEvent.click(screen.getByText('bung chỉ'));
    await waitFor(() => {
      expect(screen.getByText('Review Feed Filtered')).toBeTruthy();
    });
  });

  it('notificationService syncs from REST API and updates unread count on markAsRead', async () => {
    localStorage.setItem('absa_token', 'valid-token');
    globalThis.fetch = vi.fn((url, opts) => {
      if (opts?.method === 'PUT') {
        return Promise.resolve({ ok: true, status: 200, json: async () => ({ is_read: true }) });
      }
      return Promise.resolve({
        ok: true,
        status: 200,
        json: async () => ({
          items: [
            {
              id: '11111111-1111-1111-1111-111111111111',
              type: 'NEGATIVE_SPIKE',
              severity: 'CRITICAL',
              title: 'Đột biến tiêu cực',
              message: '3 đánh giá 1 sao liên tiếp',
              is_read: false,
              created_at: new Date().toISOString(),
            },
          ],
          unread_count: 1,
        }),
      });
    });

    const items = await notificationService.syncFromServer();
    expect(items).toHaveLength(1);
    expect(notificationService.getUnreadCount()).toBe(1);

    notificationService.markAsRead('11111111-1111-1111-1111-111111111111');
    expect(notificationService.getUnreadCount()).toBe(0);
  });

  it('apiClient performs single-flight refresh on 401 and retries original request', async () => {
    localStorage.setItem('absa_token', 'expired-token');
    let protectedCalls = 0;
    let refreshCalls = 0;

    globalThis.fetch = vi.fn((url) => {
      if (url.includes('/api/v1/auth/refresh-token')) {
        refreshCalls++;
        return Promise.resolve({
          ok: true,
          status: 200,
          json: async () => ({ access_token: 'fresh-token', user: { email: 'a@b.vn' } }),
        });
      }
      protectedCalls++;
      if (protectedCalls <= 2) {
        return Promise.resolve({ ok: false, status: 401, json: async () => ({ detail: 'Expired' }) });
      }
      return Promise.resolve({ ok: true, status: 200, json: async () => ({ ok: true }) });
    });

    const [r1, r2] = await Promise.all([
      apiClient.get('/api/v1/notifications'),
      apiClient.get('/api/v1/tickets'),
    ]);

    expect(r1.ok).toBe(true);
    expect(r2.ok).toBe(true);
    expect(refreshCalls).toBe(1);
    expect(localStorage.getItem('absa_token')).toBe('fresh-token');
  });

  it('notificationService reads auth token from sessionStorage when localStorage is empty', async () => {
    sessionStorage.setItem('absa_token', 'session-only-token');
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({
        items: [
          {
            id: '22222222-2222-2222-2222-222222222222',
            type: 'TICKET_CREATED',
            severity: 'WARNING',
            title: 'Ticket SLA',
            message: 'Ticket mới từ đánh giá 1 sao',
            is_read: false,
            created_at: new Date().toISOString(),
          },
        ],
        unread_count: 3,
      }),
    });

    const items = await notificationService.syncFromServer(true);
    expect(items).toHaveLength(1);
    expect(notificationService.getUnreadCount()).toBe(3);
    expect(globalThis.fetch).toHaveBeenCalledWith(
      expect.stringContaining('unreadOnly=true'),
      expect.objectContaining({
        headers: expect.objectContaining({ Authorization: 'Bearer session-only-token' }),
      })
    );
  });

  it('TicketsPage renders real API tickets with snake_case fields even when connectedPlatforms is empty', async () => {
    localStorage.setItem('absa_token', 'valid-token');
    globalThis.fetch = vi.fn((url) => {
      if (url.includes('/api/v1/tickets/stats')) {
        return Promise.resolve({
          ok: true,
          status: 200,
          json: async () => ({ open_count: 1, in_progress_count: 0, resolved_count: 0, urgent_count: 1, sla_breached_count: 0 }),
        });
      }
      return Promise.resolve({
        ok: true,
        status: 200,
        json: async () => ({
          items: [
            {
              id: 't-api-1',
              customer_name: 'Trần Minh Khang',
              store_name: 'HIGEN Audio Mall',
              product_name: 'Loa Bluetooth Mini',
              review_rating: 1,
              review_comment: 'Sản phẩm không lên nguồn',
              priority: 'URGENT',
              status: 'OPEN',
              assigned_to_name: 'Lê CSKH',
              due_at: new Date(Date.now() + 3600000).toISOString(),
              is_sla_breached: false,
            },
          ],
          total_count: 1,
        }),
      });
    });

    render(
      <MemoryRouter initialEntries={['/tickets']}>
        <TicketsPage />
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(screen.getByText(/Trần Minh Khang/)).toBeTruthy();
      expect(screen.getByText('HIGEN Audio Mall')).toBeTruthy();
      expect(screen.getByText(/Sản phẩm không lên nguồn/)).toBeTruthy();
    });
  });

  it('RequireRole on /tenants shows 403 Forbidden for non-SUPER_ADMIN and allows SUPER_ADMIN', async () => {
    localStorage.setItem('absa_token', 'admin-token');
    localStorage.setItem('absa_user', JSON.stringify({ email: 'admin@higen.vn', role: 'ADMIN' }));
    globalThis.fetch = vi.fn().mockResolvedValue({ ok: true, status: 200, json: async () => ([]) });

    window.history.pushState({}, '', '/tenants');
    const firstRender = render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('forbidden-page')).toBeTruthy();
      expect(screen.getByText('403 FORBIDDEN')).toBeTruthy();
    });
    firstRender.unmount();

    localStorage.setItem('absa_user', JSON.stringify({ email: 'superadmin@higen.vn', role: 'SUPER_ADMIN' }));
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ([
        { id: '00000000-0000-0000-0000-000000000001', name: 'HIGEN Enterprise', plan_tier: 'ENTERPRISE', is_active: true, quota_per_month: 50000, used_quota_this_month: 120 },
      ]),
    });

    window.history.pushState({}, '', '/tenants');
    render(<App />);

    await waitFor(() => {
      expect(screen.getByText('Quản lý Tenant Nền Tảng')).toBeTruthy();
      expect(screen.getByText('HIGEN Enterprise')).toBeTruthy();
    });
  });
});

