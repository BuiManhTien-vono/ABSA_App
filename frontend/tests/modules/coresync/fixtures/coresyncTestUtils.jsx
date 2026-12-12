import React from 'react';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import { vi } from 'vitest';
import { createAppQueryClient } from '../../../../src/lib/queryClient';

export function renderWithCoreSyncRouter(ui, { initialEntries = ['/'] } = {}) {
  const queryClient = createAppQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>{ui}</MemoryRouter>
    </QueryClientProvider>
  );
}

export function createJsonResponse(payload, status = 200) {
  return Promise.resolve({
    ok: status >= 200 && status < 300,
    status,
    json: async () => payload,
  });
}

export function buildCoreSyncSampleData() {
  const platforms = [
    { id: 1, code: 'SHOPEE', name: 'Shopee Việt Nam', is_active: true },
    { id: 2, code: 'LAZADA', name: 'Lazada Việt Nam', is_active: true },
  ];

  const stores = [
    {
      id: 'st-111',
      platform_id: 1,
      platform_code: 'SHOPEE',
      platform_name: 'Shopee Việt Nam',
      store_name: 'HIGEN Official Shopee',
      store_code_on_platform: 'SHP_001',
      status: 'CONNECTED',
      product_count: 12,
      review_count: 85,
      last_synced_at: '2026-12-10T08:00:00Z',
    },
  ];

  const products = [
    {
      id: 'pr-1',
      store_id: 'st-111',
      store_name: 'HIGEN Official Shopee',
      platform_code: 'SHOPEE',
      sku: 'HG-TWS-01',
      name: 'Tai Nghe Bluetooth HIGEN Pods Pro',
      category_name: 'Thiết bị điện tử',
      review_count: 42,
      average_rating: 4.6,
    },
  ];

  const customers = [
    {
      id: 'cu-1',
      store_id: 'st-111',
      store_name: 'HIGEN Official Shopee',
      platform_user_id: 'U_1001',
      display_name: 'Nguyễn Lan Anh',
      total_reviews_count: 5,
      risk_level: 'VIP',
    },
    {
      id: 'cu-2',
      store_id: 'st-111',
      store_name: 'HIGEN Official Shopee',
      platform_user_id: 'U_1002',
      display_name: 'Lê Văn Bom',
      total_reviews_count: 4,
      risk_level: 'POTENTIAL_BOMMER',
    },
  ];

  return { platforms, stores, products, customers };
}

export function mockFetchRouter(handler) {
  const fn = vi.fn(handler);
  globalThis.fetch = fn;
  return fn;
}

