# ISO/IEC/IEEE 29119-3 Software Test Specification — Module Engagement (Frontend)

## 1. Phạm vi & Mục tiêu
Bộ kiểm thử đơn vị và tích hợp thành phần (Component/Unit Test) cho module **Engagement** trên giao diện React (`Reviews`, `Tickets`, `Templates & Rules`, `Notifications`), đảm bảo:
- Không phụ thuộc dữ liệu giả (100% API contracts `snake_case` & `camelCase`).
- Hoạt động đúng luồng TanStack Query + Optimistic/Invalidation.
- Đáp ứng các tính năng Phase A, Phase B & Phase C: Thread Comment nội bộ Ticket, Round-Robin & SLA badge, AI Reply (LLM), Active Learning Feedback, Duyệt Draft, Templates & Automation Rules, Notification sync/read.

## 2. Danh sách Test Case (11 Cases)

| ID | Suite File | Mô tả | Kết quả kỳ vọng |
|---|---|---|---|
| `TC-FE-ENG-01` | `TicketsAndNotifications.test.jsx` | Render danh sách Ticket `snake_case` & SLA countdown trên Kanban | Hiển thị tên khách hàng, nhận xét, tên sản phẩm, trạng thái SLA (`SLA còn...` / `VI PHẠM SLA`). |
| `TC-FE-ENG-02` | `TicketsAndNotifications.test.jsx` | Mở modal Ticket, tải comments, gửi ghi chú nội bộ và đóng Ticket (`Resolve`) | Gọi `GET /comments`, `POST /comments`, `PUT /resolve` với đúng payload; đóng modal sau resolve. |
| `TC-FE-ENG-03` | `TicketsAndNotifications.test.jsx` | Chuyển đổi chế độ xem `Bảng` và lọc theo trạng thái Ticket | Bảng hiển thị cột, nút `Xử lý Ticket`, filter `Đã giải quyết` lọc đúng danh sách. |
| `TC-FE-ENG-04` | `TicketsAndNotifications.test.jsx` | `notificationService.syncFromServer` & `markAsRead` | Tải từ `/api/v1/notifications`, cập nhật unreadCount, gọi `PUT /api/v1/notifications/:id/read`. |
| `TC-FE-ENG-05` | `TicketsAndNotifications.test.jsx` | `notificationService` bỏ qua gọi mạng khi chưa đăng nhập | `sessionStorage` rỗng -> không gọi `fetch('/api/v1/notifications')`. |
| `TC-FE-ENG-06` | `TicketsAndNotifications.test.jsx` | `NotificationsPage` lọc tab `Chưa đọc` & đánh dấu tất cả đã đọc | Click `Chưa đọc` gọi `syncFromServer(true)`, click `Đánh dấu tất cả đã đọc` gọi `PUT /read-all`. |
| `TC-FE-ENG-07` | `TemplatesAndRules.test.jsx` | `ReviewFeedPage` mở chi tiết review và gợi ý trả lời AI (LLM) | Click card gọi chi tiết, click `Gợi ý trả lời AI (LLM)` gọi `POST /inference/generate-reply` và điền textarea. |
| `TC-FE-ENG-08` | `TemplatesAndRules.test.jsx` | `ReviewFeedPage` gửi hiệu đính nhãn Active Learning | Mở form `Hiệu đính nhãn AI`, chọn nhãn, gửi `POST /inference/feedback` và hiện thông báo thành công. |
| `TC-FE-ENG-09` | `TemplatesAndRules.test.jsx` | `ReviewFeedPage` gửi phản hồi thủ công và duyệt bản nháp `DRAFT` | Gọi `POST /reviews/:id/respond` và `PUT /responses/:id/approve`. |
| `TC-FE-ENG-10` | `TemplatesAndRules.test.jsx` | `TemplatesPage` hiển thị danh sách mẫu & tạo Mẫu phản hồi mới | Mở modal `Tạo Mẫu Mới`, submit `POST /api/v1/templates`. |
| `TC-FE-ENG-11` | `TemplatesAndRules.test.jsx` | `TemplatesPage` chuyển tab `Quy Tắc Tự Động`, bật/tắt & mở modal quy tắc | Click switch gọi `PUT /automation-rules/:id/toggle`; click `Tạo Quy Tắc Mới` hiển thị form cấu hình. |

