import React from 'react';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import { vi } from 'vitest';
import { AuthContext } from '../../../../src/context/auth';
import { createAppQueryClient } from '../../../../src/lib/queryClient';

export function renderWithReportingContext(
  ui,
  {
    user = { id: 'u-admin', fullName: 'Admin HIGEN', email: 'admin@higen.vn', role: 'ADMIN' },
    queryClient = createAppQueryClient(),
    initialEntries = ['/'],
  } = {}
) {
  const authValue = {
    user,
    login: vi.fn(),
    logout: vi.fn(),
    isAuthenticated: Boolean(user),
  };

  return {
    queryClient,
    ...render(
      <QueryClientProvider client={queryClient}>
        <AuthContext.Provider value={authValue}>
          <MemoryRouter initialEntries={initialEntries}>{ui}</MemoryRouter>
        </AuthContext.Provider>
      </QueryClientProvider>
    ),
  };
}

export function createJsonResponse(payload, status = 200) {
  return Promise.resolve({
    ok: status >= 200 && status < 300,
    status,
    json: async () => payload,
  });
}

export function buildReportingSampleData() {
  const kpi = {
    total_reviews: 240,
    total_stores: 2,
    positive_rate: 72.5,
    negative_rate: 15.0,
    pending_tickets: 4,
    response_rate: 88.0,
    average_rating: 4.4,
  };

  const stores = [
    { id: 'st-1', store_name: 'Shopee Mall Chính Hãng', review_count: 150, platform_code: 'SHOPEE' },
  ];

  const auditLogs = [
    {
      id: 'log-1',
      userId: 'u-admin',
      userEmail: 'admin@higen.vn',
      action: 'MODIFIED',
      entityName: 'TenantSetting',
      entityId: 'ts-1',
      details: 'Cập nhật Telegram Bot & ngưỡng cảnh báo',
      oldValuesJson: JSON.stringify({ TelegramBotTokenEncrypted: '[REDACTED]', NegativeSpikeThreshold: 3 }),
      newValuesJson: JSON.stringify({ TelegramBotTokenEncrypted: '[REDACTED]', NegativeSpikeThreshold: 5 }),
      createdAt: '2026-12-11T09:30:00Z',
    },
  ];

  const sessions = [
    {
      id: 'sess-1',
      created_by_ip: '127.0.0.1',
      expires_at: '2026-12-20T09:00:00Z',
      is_current: true,
    },
    {
      id: 'sess-2',
      created_by_ip: '192.168.1.42',
      expires_at: '2026-12-19T09:00:00Z',
      is_current: false,
    },
  ];

  return { kpi, stores, auditLogs, sessions };
}

export function mockFetchRouter(handler) {
  const fn = vi.fn(handler);
  globalThis.fetch = fn;
  return fn;
}

