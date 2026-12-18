import { describe, it, expect, beforeEach, vi } from 'vitest';
import { screen, waitFor, fireEvent } from '@testing-library/react';
import TicketsPage from '../../../../src/pages/TicketsPage';
import NotificationsPage from '../../../../src/pages/NotificationsPage';
import { notificationService } from '../../../../src/services/notificationService';
import {
  renderWithEngagementRouter,
  createJsonResponse,
  buildEngagementSampleData,
  mockFetchRouter,
} from '../fixtures/engagementTestUtils';

describe('Engagement Module - Tickets & Notifications', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    sessionStorage.clear();
    notificationService.notifications = [];
  });

  it('[TC-FE-ENG-01] TicketsPage renders snake_case tickets with SLA countdown from API', async () => {
    const { tickets } = buildEngagementSampleData();
    mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/tickets/stats')) {
        return createJsonResponse({ open: 1, in_progress: 0, resolved: 1, total: 2 });
      }
      if (String(url).includes('/api/v1/tickets')) {
        return createJsonResponse({ items: tickets, totalCount: 2 });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TicketsPage />);

    expect(await screen.findByText(/Phạm Thị Hoa/)).toBeInTheDocument();
    expect(screen.getByText(/Sản phẩm bị móp nắp khi nhận hàng/)).toBeInTheDocument();
    expect(screen.getByText(/Bình giữ nhiệt Lock&Lock/)).toBeInTheDocument();
    expect(screen.getByText(/SLA còn/)).toBeInTheDocument();
  });

  it('[TC-FE-ENG-02] TicketsPage loads comments, posts internal comment, and resolves ticket', async () => {
    const { tickets } = buildEngagementSampleData();
    const fetchMock = mockFetchRouter((url, opts = {}) => {
      const target = String(url);
      if (target.includes('/api/v1/tickets/stats')) {
        return createJsonResponse({ open: 1, in_progress: 0, resolved: 1, total: 2 });
      }
      if (target.includes('/api/v1/tickets/tk-101/comments')) {
        if ((opts.method || 'GET').toUpperCase() === 'POST') {
          return createJsonResponse({
            id: 'cm-2',
            authorName: 'Quản lý CSKH',
            content: 'Đã gọi điện xác nhận đổi hàng mới',
            isInternal: true,
            createdAt: '2026-12-11T10:05:00Z',
          });
        }
        return createJsonResponse([
          {
            id: 'cm-1',
            authorName: 'Bot Hệ Thống',
            content: 'Ticket tự động tạo từ đánh giá 1 sao',
            isInternal: true,
            createdAt: '2026-12-11T10:00:00Z',
          },
        ]);
      }
      if (target.includes('/api/v1/tickets/tk-101/resolve')) {
        return createJsonResponse({ ...tickets[0], status: 'RESOLVED' });
      }
      if (target.includes('/api/v1/tickets/tk-101')) {
        return createJsonResponse(tickets[0]);
      }
      if (target.includes('/api/v1/tickets')) {
        return createJsonResponse({ items: tickets, totalCount: 2 });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TicketsPage />);

    const cardComment = await screen.findByText(/Sản phẩm bị móp nắp khi nhận hàng/);
    fireEvent.click(cardComment);

    expect(await screen.findByText('Ticket tự động tạo từ đánh giá 1 sao')).toBeInTheDocument();

    const commentInput = screen.getByPlaceholderText('Thêm ghi chú trao đổi nội bộ...');
    fireEvent.change(commentInput, { target: { value: 'Đã gọi điện xác nhận đổi hàng mới' } });
    fireEvent.submit(commentInput.closest('form'));

    expect(await screen.findByText('Đã gọi điện xác nhận đổi hàng mới')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /^RESOLVED$/i }));
    const resTextarea = screen.getByPlaceholderText(/Ví dụ: Đã gọi điện xin lỗi khách hàng/i);
    fireEvent.change(resTextarea, { target: { value: 'Hoàn tiền và tặng voucher 50k' } });
    fireEvent.click(screen.getByRole('button', { name: /Lưu thay đổi/i }));

    await waitFor(() => {
      const resolveCall = fetchMock.mock.calls.find(([u]) => String(u).includes('/api/v1/tickets/tk-101/resolve'));
      expect(resolveCall).toBeDefined();
      expect(JSON.parse(resolveCall[1].body)).toEqual({ resolution_notes: 'Hoàn tiền và tặng voucher 50k' });
    });
  });

  it('[TC-FE-ENG-03] TicketsPage switches to table view and filters by status', async () => {
    const { tickets } = buildEngagementSampleData();
    mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/tickets/stats')) {
        return createJsonResponse({ open: 1, in_progress: 0, resolved: 1, total: 2 });
      }
      if (String(url).includes('/api/v1/tickets')) {
        return createJsonResponse({ items: tickets, totalCount: 2 });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TicketsPage />);

    await screen.findByText(/Phạm Thị Hoa/);
    fireEvent.click(screen.getByRole('button', { name: /Bảng/i }));
    expect(screen.getAllByRole('button', { name: /Xử lý Ticket/i }).length).toBe(2);

    fireEvent.click(screen.getByRole('button', { name: /Đã giải quyết \(1\)/i }));
    expect(await screen.findByText(/Trần Văn Nam/)).toBeInTheDocument();
    expect(screen.queryByText(/Phạm Thị Hoa/)).not.toBeInTheDocument();
  });

  it('[TC-FE-ENG-07] TicketsPage groups by platform tabs and drills down into a specific shop', async () => {
    const shopeeStoreId = 'st-shopee-1';
    const lazadaStoreId = 'st-lazada-1';
    const stores = [
      { id: shopeeStoreId, store_name: 'HIGEN Official Shopee', platform_code: 'SHOPEE', store_code_on_platform: 'SP-01', status: 'CONNECTED' },
      { id: lazadaStoreId, store_name: 'TechZone Lazada Flagship', platform_code: 'LAZADA', store_code_on_platform: 'LZ-01', status: 'CONNECTED' },
    ];
    const allTickets = [
      {
        id: 'tk-sp-1',
        review_id: 'rv-1',
        store_id: shopeeStoreId,
        store_name: 'HIGEN Official Shopee',
        platform_code: 'SHOPEE',
        product_name: 'Tai nghe HIGEN Air',
        customer_name: 'Nguyễn Minh A',
        review_rating: 1,
        review_comment: 'Tai nghe lỗi bên trái',
        priority: 'URGENT',
        status: 'OPEN',
      },
      {
        id: 'tk-lz-1',
        review_id: 'rv-2',
        store_id: lazadaStoreId,
        store_name: 'TechZone Lazada Flagship',
        platform_code: 'LAZADA',
        product_name: 'Bàn phím cơ TZ-75',
        customer_name: 'Lê Hoàng B',
        review_rating: 2,
        review_comment: 'Phím bị liệt nút Space',
        priority: 'HIGH',
        status: 'OPEN',
      },
    ];
    const statsPayload = {
      open_count: 2,
      in_progress_count: 0,
      resolved_count: 0,
      urgent_count: 2,
      sla_breached_count: 0,
      by_store: [
        { store_id: shopeeStoreId, store_name: 'HIGEN Official Shopee', platform_code: 'SHOPEE', total_count: 1, open_count: 1, in_progress_count: 0, resolved_count: 0, urgent_count: 1, sla_breached_count: 0 },
        { store_id: lazadaStoreId, store_name: 'TechZone Lazada Flagship', platform_code: 'LAZADA', total_count: 1, open_count: 1, in_progress_count: 0, resolved_count: 0, urgent_count: 1, sla_breached_count: 0 },
      ],
    };

    const fetchMock = mockFetchRouter((url) => {
      const target = String(url);
      if (target.includes('/api/v1/stores')) {
        return createJsonResponse({ items: stores, totalCount: 2 });
      }
      if (target.includes('/api/v1/tickets/stats')) {
        return createJsonResponse(statsPayload);
      }
      if (target.includes('/api/v1/tickets')) {
        if (target.includes(`storeId=${shopeeStoreId}`)) {
          return createJsonResponse({ items: [allTickets[0]], totalCount: 1 });
        }
        return createJsonResponse({ items: allTickets, totalCount: 2 });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<TicketsPage />);

    // Platform tabs & both shop cards appear
    expect(await screen.findByTestId(`ticket-shop-card-${shopeeStoreId}`)).toBeInTheDocument();
    expect(screen.getByTestId(`ticket-shop-card-${lazadaStoreId}`)).toBeInTheDocument();

    // Click Shopee shop card -> drills down to that shop only
    fireEvent.click(screen.getByTestId(`ticket-shop-card-${shopeeStoreId}`));

    expect(await screen.findByTestId('active-shop-banner')).toBeInTheDocument();
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining(`storeId=${shopeeStoreId}`),
        expect.anything()
      );
    });
    expect(screen.getByText(/Tai nghe HIGEN Air/)).toBeInTheDocument();
    expect(screen.queryByText(/Bàn phím cơ TZ-75/)).not.toBeInTheDocument();

    // Click back button -> returns to all shops grid
    fireEvent.click(screen.getByRole('button', { name: /Tất cả gian hàng/i }));
    expect(await screen.findByTestId(`ticket-shop-card-${lazadaStoreId}`)).toBeInTheDocument();
  });

  it('[TC-FE-ENG-04] notificationService.syncFromServer fetches notifications and marks read via API', async () => {
    sessionStorage.setItem('absa_token', 'fake-token-123');
    const notifId = '11111111-1111-1111-1111-111111111111';
    const fetchMock = mockFetchRouter((url) => {
      if (String(url).includes(`/api/v1/notifications/${notifId}/read`)) {
        return createJsonResponse({ success: true });
      }
      if (String(url).includes('/api/v1/notifications')) {
        return createJsonResponse({
          items: [
            {
              id: notifId,
              type: 'NEGATIVE_REVIEW',
              title: 'Đánh giá tiêu cực mới',
              message: 'Khách hàng A vừa đánh giá 1 sao',
              link: '/reviews',
              isRead: false,
              createdAt: new Date().toISOString(),
            },
          ],
          unreadCount: 1,
        });
      }
      return createJsonResponse({});
    });

    const synced = await notificationService.syncFromServer();
    expect(synced).toHaveLength(1);
    expect(notificationService.getUnreadCount()).toBe(1);

    notificationService.markAsRead(notifId);
    expect(notificationService.getUnreadCount()).toBe(0);
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining(`/api/v1/notifications/${notifId}/read`),
        expect.objectContaining({ method: 'PUT' })
      );
    });
  });

  it('[TC-FE-ENG-05] notificationService skips API fetch when sessionStorage has no token', async () => {
    const fetchMock = mockFetchRouter(() => createJsonResponse({ items: [] }));
    const result = await notificationService.syncFromServer();
    expect(result).toEqual([]);
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('[TC-FE-ENG-06] NotificationsPage filters Unread tab and marks all notifications read', async () => {
    sessionStorage.setItem('absa_token', 'fake-token-123');
    notificationService.saveNotifications([
      {
        id: 'n-1',
        type: 'warning',
        category: 'ai_alert',
        title: 'Cảnh báo 1 sao',
        message: 'Hàng lỗi',
        link: '/reviews',
        read: false,
        timestamp: Date.now(),
      },
      {
        id: 'n-2',
        type: 'system',
        category: 'system',
        title: 'Đồng bộ hoàn tất',
        message: 'Đã đồng bộ Shopee',
        link: '/connect',
        read: true,
        timestamp: Date.now() - 1000,
      },
    ], 1);

    const fetchMock = mockFetchRouter((url) => {
      if (String(url).includes('/api/v1/notifications/read-all')) {
        return createJsonResponse({ updated: 1 });
      }
      if (String(url).includes('/api/v1/notifications')) {
        return createJsonResponse({
          items: [
            { id: 'n-1', type: 'NEGATIVE_REVIEW', title: 'Cảnh báo 1 sao', message: 'Hàng lỗi', isRead: false, createdAt: new Date().toISOString() },
          ],
          unreadCount: 1,
        });
      }
      return createJsonResponse({});
    });

    renderWithEngagementRouter(<NotificationsPage />);

    expect(screen.getByText('Cảnh báo 1 sao')).toBeInTheDocument();
    expect(screen.getByText('Đồng bộ hoàn tất')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('tab', { name: /Chưa đọc/i }));
    expect(screen.getByText('Cảnh báo 1 sao')).toBeInTheDocument();
    expect(screen.queryByText('Đồng bộ hoàn tất')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Đánh dấu tất cả đã đọc/i }));
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/notifications/read-all'),
        expect.objectContaining({ method: 'PUT' })
      );
    });
  });
});
