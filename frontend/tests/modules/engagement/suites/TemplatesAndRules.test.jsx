import { describe, it, expect, beforeEach, vi } from 'vitest';
import { screen, waitFor, fireEvent } from '@testing-library/react';
import ReviewFeedPage from '../../../../src/pages/ReviewFeedPage';
import TemplatesPage from '../../../../src/pages/TemplatesPage';
import {
  renderWithEngagementRouter,
  createJsonResponse,
  buildEngagementSampleData,
  mockFetchRouter,
} from '../fixtures/engagementTestUtils';

describe('Engagement Module - ReviewFeed AI, Active Learning & Templates/Rules', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  function setupReviewFeedFetch(customHandler) {
    const { reviews, templates } = buildEngagementSampleData();
    return mockFetchRouter((url, opts) => {
      if (customHandler) {
        const res = customHandler(url, opts);
        if (res) return res;
      }
      const target = String(url);
      if (target.includes('/api/v1/stores')) {
        return createJsonResponse({ items: [{ id: 'st-1', store_name: 'Shopee Official', platform_name: 'Shopee' }] });
      }
      if (target.includes('/api/v1/templates')) {
        return createJsonResponse({ items: templates });
      }
      if (target.includes('/api/v1/reviews/rv-201/responses')) {
        return createJsonResponse([
          {
            id: 'resp-draft-1',
            status: 'DRAFT',
            responseType: 'AI_DRAFT',
            responseText: 'Bản nháp xin lỗi khách hàng về pin',
            createdAt: '2026-12-10T10:00:00Z',
          },
        ]);
      }
      if (target.includes('/api/v1/reviews/rv-201')) {
        return createJsonResponse(reviews[0]);
      }
      if (target.includes('/api/v1/reviews')) {
        return createJsonResponse({ items: reviews, totalCount: 1 });
      }
      return createJsonResponse({});
    });
  }

  it('[TC-FE-ENG-07] ReviewFeedPage opens review detail and generates LLM reply suggestion', async () => {
    setupReviewFeedFetch((url) => {
      if (String(url).includes('/api/v1/inference/generate-reply')) {
        return createJsonResponse({
          insight: {
            suggested_seller_response: 'Dạ shop rất xin lỗi bạn Quân về thời lượng pin, bạn nhắn tin shop hỗ trợ bảo hành nhé!',
          },
        });
      }
      return null;
    });

    renderWithEngagementRouter(<ReviewFeedPage />);

    const card = await screen.findByText('Pin hơi yếu nhưng đóng gói cẩn thận');
    fireEvent.click(card);

    const llmBtn = await screen.findByRole('button', { name: /Gợi ý trả lời AI \(LLM\)/i });
    fireEvent.click(llmBtn);

    expect(
      await screen.findByDisplayValue(/Dạ shop rất xin lỗi bạn Quân về thời lượng pin/i)
    ).toBeInTheDocument();
  });

  it('[TC-FE-ENG-08] ReviewFeedPage submits Active Learning label correction feedback', async () => {
    const fetchMock = setupReviewFeedFetch((url) => {
      if (String(url).includes('/api/v1/inference/feedback')) {
        return createJsonResponse({ id: 'fb-1', status: 'RECORDED' });
      }
      return null;
    });

    renderWithEngagementRouter(<ReviewFeedPage />);

    fireEvent.click(await screen.findByText('Pin hơi yếu nhưng đóng gói cẩn thận'));
    fireEvent.click(await screen.findByRole('button', { name: /Hiệu đính nhãn AI/i }));

    const notesInput = screen.getByPlaceholderText('Ghi chú lý do hiệu đính (tùy chọn)...');
    fireEvent.change(notesInput, { target: { value: 'Khách khen đóng gói nên là MIXED' } });
    fireEvent.click(screen.getByRole('button', { name: /Gửi nhãn hiệu đính/i }));

    expect(await screen.findByText('Đã lưu nhãn hiệu đính phục vụ Active Learning!')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/v1/inference/feedback'),
      expect.objectContaining({ method: 'POST' })
    );
  });

  it('[TC-FE-ENG-09] ReviewFeedPage sends manual reply and approves DRAFT response', async () => {
    const fetchMock = setupReviewFeedFetch((url) => {
      if (String(url).includes('/api/v1/reviews/rv-201/respond')) {
        return createJsonResponse({ id: 'resp-new', status: 'SENT' });
      }
      if (String(url).includes('/api/v1/responses/resp-draft-1/approve')) {
        return createJsonResponse({ id: 'resp-draft-1', status: 'SENT' });
      }
      return null;
    });

    renderWithEngagementRouter(<ReviewFeedPage />);

    fireEvent.click(await screen.findByText('Pin hơi yếu nhưng đóng gói cẩn thận'));

    const approveBtn = await screen.findByRole('button', { name: /Duyệt & Gửi phản hồi/i });
    fireEvent.click(approveBtn);

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/responses/resp-draft-1/approve'),
        expect.objectContaining({ method: 'PUT' })
      );
    });

    fireEvent.click(screen.getByRole('button', { name: /Gửi Phản hồi ngay/i }));
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/reviews/rv-201/respond'),
        expect.objectContaining({ method: 'POST' })
      );
    });
  });

  it('[TC-FE-ENG-10] TemplatesPage lists templates and opens create template modal to POST', async () => {
    const { templates, rules } = buildEngagementSampleData();
    const fetchMock = mockFetchRouter((url, opts = {}) => {
      const target = String(url);
      if (target.includes('/api/v1/templates')) {
        if ((opts.method || 'GET').toUpperCase() === 'POST') {
          return createJsonResponse({ id: 'tpl-new', title: 'Cảm ơn 5 sao' });
        }
        return createJsonResponse({ items: templates });
      }
      if (target.includes('/api/v1/automation-rules')) {
        return createJsonResponse({ items: rules });
      }
      if (target.includes('/api/v1/stores')) {
        return createJsonResponse({ items: [{ id: 'st-1', store_name: 'Shopee Official' }] });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TemplatesPage />);

    expect(await screen.findByText('Xin lỗi giao trễ')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Tạo Mẫu Mới/i }));

    const inputs = screen.getAllByRole('textbox');
    fireEvent.change(inputs[0], { target: { value: 'Cảm ơn 5 sao' } });
    fireEvent.change(inputs[1], { target: { value: 'Cảm ơn {customer_name} đã ủng hộ shop!' } });

    fireEvent.click(screen.getByRole('button', { name: /Lưu mẫu/i }));

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/templates'),
        expect.objectContaining({ method: 'POST' })
      );
    });
  });

  it('[TC-FE-ENG-11] TemplatesPage switches to Automation Rules tab and toggles a rule', async () => {
    const { templates, rules } = buildEngagementSampleData();
    const fetchMock = mockFetchRouter((url) => {
      const target = String(url);
      if (target.includes('/api/v1/templates')) {
        return createJsonResponse({ items: templates });
      }
      if (target.includes('/api/v1/automation-rules/rule-1/toggle')) {
        return createJsonResponse({ ...rules[0], is_enabled: false });
      }
      if (target.includes('/api/v1/automation-rules')) {
        return createJsonResponse({ items: rules });
      }
      if (target.includes('/api/v1/stores')) {
        return createJsonResponse({ items: [{ id: 'st-1', store_name: 'Shopee Official' }] });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TemplatesPage />);

    await screen.findByText('Xin lỗi giao trễ');
    fireEvent.click(screen.getByRole('button', { name: /Quy Tắc Tự Động/i }));

    expect(await screen.findByText('Tự động trả lời 5 sao')).toBeInTheDocument();
    const toggleBtn = document.querySelector('.toggle-switch');
    expect(toggleBtn).not.toBeNull();
    fireEvent.click(toggleBtn);

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/automation-rules/rule-1/toggle'),
        expect.objectContaining({ method: 'PUT' })
      );
    });

    fireEvent.click(screen.getByRole('button', { name: /Tạo Quy Tắc Mới/i }));
    expect(screen.getByText(/Tạo Quy Tắc Tự Động Mới/i)).toBeInTheDocument();
  });
});
