import { describe, it, expect, beforeEach, vi } from 'vitest';
import { screen, waitFor, fireEvent } from '@testing-library/react';
import OverviewPage from '../../../../src/pages/OverviewPage';
import AuditLogsPage from '../../../../src/pages/AuditLogsPage';
import SettingsPage from '../../../../src/pages/SettingsPage';
import { createAppQueryClient } from '../../../../src/lib/queryClient';
import {
  renderWithReportingContext,
  createJsonResponse,
  buildReportingSampleData,
  mockFetchRouter,
} from '../fixtures/reportingTestUtils';

describe('Reporting & Governance Module - Overview, AuditLogs & Settings', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  function setupOverviewFetch(customHandler) {
    const { kpi, stores } = buildReportingSampleData();
    return mockFetchRouter((url, opts) => {
      if (customHandler) {
        const res = customHandler(url, opts);
        if (res) return res;
      }
      const target = String(url);
      if (target.includes('/api/v1/stores')) return createJsonResponse({ items: stores });
      if (target.includes('/api/v1/dashboard/kpi')) return createJsonResponse(kpi);
      if (target.includes('/api/v1/dashboard/sentiment-trend')) {
        return createJsonResponse([{ date: '2026-12-10', pos_count: 15, neu_count: 3, neg_count: 2 }]);
      }
      if (target.includes('/api/v1/dashboard/platform-distribution')) {
        return createJsonResponse([{ platform_code: 'SHOPEE', platform_name: 'Shopee', percentage: 100 }]);
      }
      if (target.includes('/api/v1/dashboard/negative-spikes')) {
        return createJsonResponse([{ product_id: 'p-1', product_name: 'Sạc dự phòng 20000mAh', store_name: 'Shopee Mall', neg_count: 8, neg_percent: 32 }]);
      }
      if (target.includes('/api/v1/dashboard/recent-reviews')) {
        return createJsonResponse([]);
      }
      if (target.includes('/api/v1/dashboard/aspect-summary')) {
        return createJsonResponse([]);
      }
      return createJsonResponse({});
    });
  }

  it('[TC-FE-REP-01] OverviewPage renders real KPI and hides export controls for CSKH_STAFF while showing for ADMIN', async () => {
    setupOverviewFetch();

    const { unmount } = renderWithReportingContext(<OverviewPage />, {
      user: { id: 'u-staff', email: 'cskh@higen.vn', role: 'CSKH_STAFF' },
    });

    expect((await screen.findAllByText('Sạc dự phòng 20000mAh')).length).toBeGreaterThanOrEqual(1);
    expect(screen.queryByLabelText('Từ ngày xuất báo cáo')).not.toBeInTheDocument();
    unmount();

    renderWithReportingContext(<OverviewPage />, {
      user: { id: 'u-admin', email: 'admin@higen.vn', role: 'ADMIN' },
    });

    expect(await screen.findByLabelText('Từ ngày xuất báo cáo')).toBeInTheDocument();
  });

  it('[TC-FE-REP-02] OverviewPage reuses TanStack Query cache on remount and refetches on invalidateQueries', async () => {
    const fetchMock = setupOverviewFetch();
    const sharedQc = createAppQueryClient();

    const { unmount } = renderWithReportingContext(<OverviewPage />, { queryClient: sharedQc });
    expect((await screen.findAllByText('Sạc dự phòng 20000mAh')).length).toBeGreaterThanOrEqual(1);
    const firstCallCount = fetchMock.mock.calls.filter(([u]) => String(u).includes('/api/v1/dashboard/kpi')).length;
    expect(firstCallCount).toBe(1);
    unmount();

    renderWithReportingContext(<OverviewPage />, { queryClient: sharedQc });
    expect((await screen.findAllByText('Sạc dự phòng 20000mAh')).length).toBeGreaterThanOrEqual(1);
    const cachedCallCount = fetchMock.mock.calls.filter(([u]) => String(u).includes('/api/v1/dashboard/kpi')).length;
    expect(cachedCallCount).toBe(1);

    await sharedQc.invalidateQueries({ queryKey: ['dashboard'] });
    await waitFor(() => {
      const afterInvalidate = fetchMock.mock.calls.filter(([u]) => String(u).includes('/api/v1/dashboard/kpi')).length;
      expect(afterInvalidate).toBe(2);
    });
  });

  it('[TC-FE-REP-03] OverviewPage deletes selected store after confirmation', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const fetchMock = setupOverviewFetch((url, opts = {}) => {
      if (String(url).includes('/api/v1/stores/st-1') && (opts.method || 'GET').toUpperCase() === 'DELETE') {
        return createJsonResponse({ deleted: true });
      }
      return null;
    });

    renderWithReportingContext(<OverviewPage />);

    const select = await screen.findByDisplayValue('Tất cả tập dữ liệu (Tổng hợp SQL Database)');
    await waitFor(() => {
      expect(screen.getByText(/Shopee Mall Chính Hãng/)).toBeInTheDocument();
    });
    fireEvent.change(select, { target: { value: 'st-1' } });

    const delBtn = await screen.findByRole('button', { name: /Xóa Tập Dữ Liệu Này/i });
    fireEvent.click(delBtn);

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/stores/st-1'),
        expect.objectContaining({ method: 'DELETE' })
      );
    });
  });

  it('[TC-FE-REP-04] AuditLogsPage displays logs with [REDACTED] secrets and opens JSON Diff modal', async () => {
    const { auditLogs } = buildReportingSampleData();
    mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/audit-logs')) {
        return createJsonResponse({ items: auditLogs, totalCount: 1 });
      }
      return createJsonResponse({});
    });

    renderWithReportingContext(<AuditLogsPage />);

    expect(await screen.findByText('TenantSetting')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Xem Diff/i }));

    expect(await screen.findByText(/Chi tiết Thay đổi — TenantSetting \(MODIFIED\)/i)).toBeInTheDocument();
    expect(screen.getAllByText('[REDACTED]').length).toBeGreaterThanOrEqual(2);
    expect(screen.getByText('NegativeSpikeThreshold')).toBeInTheDocument();
  });

  it('[TC-FE-REP-05] SettingsPage enforces admin tabs visibility and revokes active session', async () => {
    const { sessions } = buildReportingSampleData();
    const fetchMock = mockFetchRouter((url, opts = {}) => {
      const target = String(url);
      if (target.includes('/api/v1/auth/sessions/sess-2') && (opts.method || 'GET').toUpperCase() === 'DELETE') {
        return createJsonResponse({ revoked: true });
      }
      if (target.includes('/api/v1/auth/sessions')) {
        return createJsonResponse(sessions);
      }
      if (target.includes('/api/v1/settings/tenant')) {
        return createJsonResponse({ negative_spike_threshold: 3, negative_spike_window_minutes: 60 });
      }
      if (target.includes('/api/v1/inference/feedback/stats')) {
        return createJsonResponse({ total_feedback: 5 });
      }
      return createJsonResponse({});
    });

    renderWithReportingContext(<SettingsPage />, {
      user: { id: 'u-admin', email: 'admin@higen.vn', role: 'ADMIN' },
    });

    expect(screen.getByRole('button', { name: /Cảnh báo Đa kênh/i })).toBeInTheDocument();
    expect(await screen.findByText(/IP: 192\.168\.1\.42/)).toBeInTheDocument();

    const revokeButtons = screen.getAllByRole('button', { name: /Thu hồi/i });
    fireEvent.click(revokeButtons[1]);

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/auth/sessions/sess-2'),
        expect.objectContaining({ method: 'DELETE' })
      );
    });
    expect(await screen.findByText('Đã thu hồi phiên đăng nhập.')).toBeInTheDocument();
  });

  it('[TC-FE-REP-06] SettingsPage saves Tenant alerting settings and runs Keyword Backfill', async () => {
    const fetchMock = mockFetchRouter((url, opts = {}) => {
      const target = String(url);
      if (target.includes('/api/v1/auth/sessions')) return createJsonResponse([]);
      if (target.includes('/api/v1/settings/tenant')) {
        if ((opts.method || 'GET').toUpperCase() === 'PUT') {
          return createJsonResponse({ negative_spike_threshold: 5 });
        }
        return createJsonResponse({ negative_spike_threshold: 3, negative_spike_window_minutes: 60 });
      }
      if (target.includes('/api/v1/inference/feedback/stats')) {
        return createJsonResponse({ total_feedback: 12 });
      }
      if (target.includes('/api/v1/inference/keywords/backfill')) {
        return createJsonResponse({ updated_reviews: 42 });
      }
      return createJsonResponse({});
    });

    renderWithReportingContext(<SettingsPage />, {
      user: { id: 'u-admin', email: 'admin@higen.vn', role: 'ADMIN' },
    });

    fireEvent.click(screen.getByRole('button', { name: /Cảnh báo Đa kênh/i }));
    fireEvent.click(screen.getByRole('button', { name: /Lưu Cấu hình Cảnh báo/i }));

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/settings/tenant'),
        expect.objectContaining({ method: 'PUT' })
      );
    });

    fireEvent.click(screen.getByRole('button', { name: /Active Learning & AI/i }));
    fireEvent.click(screen.getByRole('button', { name: /Backfill Từ khóa Word Cloud/i }));

    expect(await screen.findByText('Đã hoàn tất backfill từ khóa Word Cloud!')).toBeInTheDocument();
  });
});
