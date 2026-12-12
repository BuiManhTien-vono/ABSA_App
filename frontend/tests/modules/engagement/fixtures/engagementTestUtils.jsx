import React from 'react';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import { vi } from 'vitest';
import { createAppQueryClient } from '../../../../src/lib/queryClient';

export function renderWithEngagementRouter(ui, { initialEntries = ['/'] } = {}) {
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

export function buildEngagementSampleData() {
  const futureDue = new Date(Date.now() + 3 * 60 * 60 * 1000).toISOString();

  const tickets = [
    {
      id: 'tk-101',
      customer_name: 'Phạm Thị Hoa',
      product_name: 'Bình giữ nhiệt Lock&Lock',
      store_name: 'Shopee Official',
      review_rating: 1,
      review_comment: 'Sản phẩm bị móp nắp khi nhận hàng',
      priority: 'URGENT',
      status: 'OPEN',
      assigned_to_name: 'Nhân viên CSKH A',
      due_at: futureDue,
      is_sla_breached: false,
    },
    {
      id: 'tk-102',
      customer_name: 'Trần Văn Nam',
      product_name: 'Tai nghe Bluetooth',
      store_name: 'Lazada Mall',
      review_rating: 2,
      review_comment: 'Giao hàng quá chậm trễ',
      priority: 'HIGH',
      status: 'RESOLVED',
      assigned_to_name: 'Nhân viên CSKH B',
      resolution_notes: 'Đã gửi voucher bù',
    },
  ];

  const reviews = [
    {
      id: 'rv-201',
      storeId: 'st-1',
      storeName: 'Shopee Official',
      customerName: 'Nguyễn Minh Quân',
      productName: 'Tai nghe Bluetooth HIGEN',
      rating: 2,
      commentText: 'Pin hơi yếu nhưng đóng gói cẩn thận',
      overallSentiment: 'NEG',
      status: 'PENDING',
      reviewCreatedAt: '2026-12-10T09:00:00Z',
      aspects: [
        { id: 'asp-1', macroCategory: 'PRODUCT', microAspect: 'Pin', sentiment: 'NEG', sentimentScore: 0.91 },
        { id: 'asp-2', macroCategory: 'PACKAGING', microAspect: 'Đóng gói', sentiment: 'POS', sentimentScore: 0.88 },
      ],
    },
  ];

  const templates = [
    {
      id: 'tpl-1',
      store_id: 'st-1',
      store_name: 'Shopee Official',
      title: 'Xin lỗi giao trễ',
      content_template: 'Chào {customer_name}, shop xin lỗi vì đơn {product_name} giao chậm.',
      target_rating: 2,
      target_sentiment: 'NEG',
      target_aspect: 'SHIPPING',
      is_active: true,
    },
  ];

  const rules = [
    {
      id: 'rule-1',
      store_id: 'st-1',
      store_name: 'Shopee Official',
      rule_name: 'Tự động trả lời 5 sao',
      min_rating: 5,
      max_rating: 5,
      apply_sentiments_json: '["POS"]',
      action_type: 'AUTO_REPLY_IMMEDIATELY',
      delay_minutes: 0,
      selected_template_id: 'tpl-1',
      selected_template_title: 'Xin lỗi giao trễ',
      use_ai_generative: false,
      auto_create_ticket: false,
      is_enabled: true,
    },
  ];

  return { tickets, reviews, templates, rules };
}

export function mockFetchRouter(handler) {
  const fn = vi.fn(handler);
  globalThis.fetch = fn;
  return fn;
}

