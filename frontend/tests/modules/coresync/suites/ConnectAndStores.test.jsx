import { describe, it, expect, beforeEach } from 'vitest';
import { screen, fireEvent, waitFor } from '@testing-library/react';
import ConnectPage from '../../../../src/pages/ConnectPage';
import {
  renderWithCoreSyncRouter,
  createJsonResponse,
  buildCoreSyncSampleData,
  mockFetchRouter,
} from '../fixtures/coresyncTestUtils';

describe('CoreSync FE — ConnectPage (P1-FE-03 / TC-FE03)', () => {
  beforeEach(() => {
    localStorage.setItem('absa_token', 'test-token');
  });

  it('[TC-FE-CS-01] ConnectPage tải dữ liệu từ API thật và không lưu mock vào localStorage', async () => {
    const { platforms, stores } = buildCoreSyncSampleData();
    const fetchMock = mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/stores/platforms')) return createJsonResponse(platforms);
      return createJsonResponse({ items: stores, total_count: 1 });
    });

    renderWithCoreSyncRouter(<ConnectPage />, { initialEntries: ['/connect'] });

    await waitFor(() => {
      expect(screen.getByText('HIGEN Official Shopee')).toBeTruthy();
    });

    expect(fetchMock.mock.calls.some(([u]) => String(u).includes('/api/v1/stores/platforms'))).toBe(true);
    expect(fetchMock.mock.calls.some(([u]) => String(u).includes('/api/v1/stores?'))).toBe(true);
    expect(localStorage.getItem('connectedPlatforms')).toBeNull();
    expect(localStorage.getItem('mockApiStores')).toBeNull();
  });

  it('[TC-FE-CS-02] ConnectPage Empty State kích hoạt POST /api/v1/sample-data/seed-catalog', async () => {
    const { platforms } = buildCoreSyncSampleData();
    let seedCalled = false;

    mockFetchRouter((url, opts) => {
      if (String(url).includes('/api/v1/sample-data/seed-catalog') && opts?.method === 'POST') {
        seedCalled = true;
        return createJsonResponse({ products_created: 5, reviews_created: 100 }, 201);
      }
      if (String(url).includes('/api/v1/stores/platforms')) return createJsonResponse(platforms);
      return createJsonResponse({ items: [], total_count: 0 });
    });

    renderWithCoreSyncRouter(<ConnectPage />, { initialEntries: ['/connect'] });

    await waitFor(() => {
      expect(screen.getByText('Khởi tạo dữ liệu mẫu')).toBeTruthy();
    });

    fireEvent.click(screen.getByRole('button', { name: /Khởi tạo dữ liệu mẫu/i }));

    await waitFor(() => {
      expect(seedCalled).toBe(true);
    });
  });

  it('[TC-FE-CS-03] ConnectPage kết nối gian hàng mới gửi POST /api/v1/stores với payload snake_case', async () => {
    const { platforms } = buildCoreSyncSampleData();
    let capturedBody = null;

    mockFetchRouter((url, opts) => {
      if (String(url).includes('/api/v1/stores/platforms')) return createJsonResponse(platforms);
      if (opts?.method === 'POST' && String(url).endsWith('/api/v1/stores')) {
        capturedBody = JSON.parse(opts.body);
        return createJsonResponse({ id: 'st-new', store_name: capturedBody.store_name }, 201);
      }
      return createJsonResponse({ items: [], total_count: 0 });
    });

    renderWithCoreSyncRouter(<ConnectPage />, { initialEntries: ['/connect'] });

    await waitFor(() => {
      expect(screen.getByText(/Shopee Việt Nam/i)).toBeTruthy();
      expect(screen.getByRole('button', { name: /Kết nối Gian hàng Mới/i })).toBeTruthy();
    });

    fireEvent.click(screen.getByRole('button', { name: /Kết nối Gian hàng Mới/i }));

    await waitFor(() => {
      expect(screen.getByRole('option', { name: 'Shopee Việt Nam' })).toBeTruthy();
    });
    fireEvent.change(screen.getByRole('combobox'), { target: { value: '1' } });
    fireEvent.change(screen.getByPlaceholderText('Ví dụ: HIGEN Official Store'), {
      target: { value: 'HIGEN Mall Test' },
    });
    fireEvent.change(screen.getByPlaceholderText('Ví dụ: SHOPEE_VN_10293'), {
      target: { value: 'SHP_TEST_99' },
    });
    fireEvent.submit(screen.getByRole('button', { name: 'Lưu Kết nối' }).closest('form'));

    await waitFor(() => {
      expect(capturedBody).not.toBeNull();
      expect(capturedBody.store_name).toBe('HIGEN Mall Test');
      expect(capturedBody.store_code_on_platform).toBe('SHP_TEST_99');
      expect(capturedBody.platform_id).toBe(1);
    });
  });

  it('[TC-FE-CS-04] ConnectPage kích hoạt đồng bộ gian hàng gửi POST /api/v1/stores/{id}/sync', async () => {
    const { platforms, stores } = buildCoreSyncSampleData();
    let syncUrl = '';

    mockFetchRouter((url, opts) => {
      if (String(url).includes('/api/v1/stores/platforms')) return createJsonResponse(platforms);
      if (opts?.method === 'POST' && String(url).includes('/sync')) {
        syncUrl = String(url);
        return createJsonResponse({ ...stores[0], last_synced_at: new Date().toISOString() });
      }
      return createJsonResponse({ items: stores, total_count: 1 });
    });

    renderWithCoreSyncRouter(<ConnectPage />, { initialEntries: ['/connect'] });

    await waitFor(() => {
      expect(screen.getByTitle('Đồng bộ ngay')).toBeTruthy();
    });

    fireEvent.click(screen.getByTitle('Đồng bộ ngay'));

    await waitFor(() => {
      expect(syncUrl).toContain('/api/v1/stores/st-111/sync');
    });
  });
});
