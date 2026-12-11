import { describe, it, expect, beforeEach } from 'vitest';
import { screen, fireEvent, waitFor } from '@testing-library/react';
import ProductsPage from '../../../../src/pages/ProductsPage';
import CustomersPage from '../../../../src/pages/CustomersPage';
import {
  renderWithCoreSyncRouter,
  createJsonResponse,
  buildCoreSyncSampleData,
  mockFetchRouter,
} from '../fixtures/coresyncTestUtils';

describe('CoreSync FE — ProductsPage & CustomersPage (P1-FE-03)', () => {
  beforeEach(() => {
    localStorage.setItem('absa_token', 'test-token');
  });

  it('[TC-FE-CS-05] ProductsPage hiển thị danh sách sản phẩm và nhóm sàn từ SQL Server', async () => {
    const { stores, products } = buildCoreSyncSampleData();
    mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/stores')) return createJsonResponse({ items: stores, total_count: 1 });
      return createJsonResponse({ items: products, total_count: 1 });
    });

    renderWithCoreSyncRouter(<ProductsPage />, { initialEntries: ['/products'] });

    await waitFor(() => {
      expect(screen.getByText('Tai Nghe Bluetooth HIGEN Pods Pro')).toBeTruthy();
      expect(screen.getByText('HG-TWS-01')).toBeTruthy();
    });
  });

  it('[TC-FE-CS-06] ProductsPage hiển thị Empty State khi chưa có sản phẩm', async () => {
    mockFetchRouter(() => createJsonResponse({ items: [], total_count: 0 }));

    renderWithCoreSyncRouter(<ProductsPage />, { initialEntries: ['/products'] });

    await waitFor(() => {
      expect(screen.getByTestId('products-empty-state')).toBeTruthy();
      expect(screen.getByText('Chưa có sản phẩm nào trong hệ thống')).toBeTruthy();
    });
  });

  it('[TC-FE-CS-07] CustomersPage hiển thị danh sách khách hàng VIP và Bomber từ API', async () => {
    const { stores, customers } = buildCoreSyncSampleData();
    mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/stores')) return createJsonResponse({ items: stores, total_count: 1 });
      return createJsonResponse({ items: customers, total_count: 2 });
    });

    renderWithCoreSyncRouter(<CustomersPage />, { initialEntries: ['/customers'] });

    await waitFor(() => {
      expect(screen.getByText('Nguyễn Lan Anh')).toBeTruthy();
      expect(screen.getByText('Lê Văn Bom')).toBeTruthy();
    });
  });

  it('[TC-FE-CS-08] CustomersPage cập nhật mức rủi ro gửi PATCH /api/v1/customers/{id}/risk-level', async () => {
    const { stores, customers } = buildCoreSyncSampleData();
    let patchMethod = '';
    let patchBody = null;
    let patchUrl = '';

    mockFetchRouter((url, opts) => {
      if (opts?.method === 'PATCH') {
        patchMethod = opts.method;
        patchUrl = String(url);
        patchBody = JSON.parse(opts.body);
        return createJsonResponse({ ...customers[1], risk_level: patchBody.risk_level });
      }
      if (String(url).includes('/api/v1/stores')) return createJsonResponse({ items: stores, total_count: 1 });
      return createJsonResponse({ items: customers, total_count: 2 });
    });

    renderWithCoreSyncRouter(<CustomersPage />, { initialEntries: ['/customers'] });

    await waitFor(() => {
      expect(screen.getByLabelText('Mức rủi ro của Lê Văn Bom')).toBeTruthy();
    });

    fireEvent.change(screen.getByLabelText('Mức rủi ro của Lê Văn Bom'), {
      target: { value: 'VIP' },
    });

    await waitFor(() => {
      expect(patchMethod).toBe('PATCH');
      expect(patchUrl).toContain('/api/v1/customers/cu-2/risk-level');
      expect(patchBody).toEqual({ risk_level: 'VIP' });
    });
  });
});

