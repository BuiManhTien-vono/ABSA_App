# ISO/IEC/IEEE 29119-3 Software Test Specification — Module Reporting & Platform Resilience (Frontend)

## 1. Phạm vi & Mục tiêu
Bộ kiểm thử đơn vị và tích hợp thành phần (Component/Unit Test) cho module **Reporting, Governance & Platform** trên giao diện React (`OverviewPage`, `AuditLogsPage`, `SettingsPage`, `apiClient`, `RequireRole` / `ForbiddenPage`, `ErrorBoundary`), đảm bảo:
- Hoạt động đúng cache TanStack Query (`useAppQuery`, `useAppMutation`, `invalidateQueries`).
- Bảo mật RBAC phía client (`CSKH_STAFF` không thấy nút Export / tab Admin; `ADMIN` vào `/tenants` hiển thị `403 FORBIDDEN`).
- Che giấu trường nhạy cảm `[REDACTED]` trên UI Audit Logs Diff Modal & quản lý phiên (`Active Sessions`).
- Xử lý an toàn lỗi render (`ErrorBoundary`) và làm mới JWT đồng thời (`Single-flight Refresh Token`).

## 2. Danh sách Test Case (10 Cases)

| ID | Suite File | Mô tả | Kết quả kỳ vọng |
|---|---|---|---|
| `TC-FE-REP-01` | `OverviewAndGovernance.test.jsx` | `OverviewPage` render KPI thực & ẩn nút Export với `CSKH_STAFF`, hiện với `ADMIN` | Hiển thị tổng số review, spike; role `CSKH_STAFF` ẩn nút Export Excel/PDF. |
| `TC-FE-REP-02` | `OverviewAndGovernance.test.jsx` | `OverviewPage` giữ cache TanStack Query khi unmount/remount & refetch sau invalidate | Lần mount 2 cùng `QueryClient` không gọi lại API; `invalidateQueries(['dashboard'])` mới refetch. |
| `TC-FE-REP-03` | `OverviewAndGovernance.test.jsx` | `OverviewPage` xóa tập dữ liệu store (`Xóa Tập Dữ Liệu Này`) | Gọi `DELETE /api/v1/stores/:id` sau `window.confirm` và invalidate `['stores']`, `['dashboard']`. |
| `TC-FE-REP-04` | `OverviewAndGovernance.test.jsx` | `AuditLogsPage` hiển thị log `[REDACTED]`, lọc hành động & mở modal Diff | Click `Xem Diff` hiển thị bảng Old/New với `[REDACTED]`. |
| `TC-FE-REP-05` | `OverviewAndGovernance.test.jsx` | `SettingsPage` phân quyền tab theo Role & thu hồi Active Session | `ADMIN` thấy đủ 4 tab; click `Thu hồi` gọi `DELETE /api/v1/auth/sessions/:id`. |
| `TC-FE-REP-06` | `OverviewAndGovernance.test.jsx` | `SettingsPage` lưu cấu hình Telegram/Webhook & chạy Backfill từ khóa AI | Submit tab `Cảnh báo Đa kênh` gọi `PUT /api/v1/settings/tenant`; click Backfill gọi `POST /inference/keywords/backfill`. |
| `TC-FE-REP-07` | `ApiClientAndResilience.test.jsx` | `apiClient` single-flight refresh token khi nhiều request 401 song song | Chỉ gọi `/api/v1/auth/refresh-token` đúng 1 lần rồi retry các request gốc. |
| `TC-FE-REP-08` | `ApiClientAndResilience.test.jsx` | `apiClient.patch` gửi method `PATCH` kèm Bearer header & xử lý `204` | Request có `method: 'PATCH'`, `Authorization: Bearer ...` và trả về `null` với 204. |
| `TC-FE-REP-09` | `ApiClientAndResilience.test.jsx` | `<App />` `RequireRole` chặn `ADMIN` vào `/tenants` và `CSKH_STAFF` vào `/audit-logs` | Render `ForbiddenPage` (`data-testid="forbidden-page"` & `'403 FORBIDDEN'`). |
| `TC-FE-REP-10` | `ApiClientAndResilience.test.jsx` | `<ErrorBoundary>` bắt lỗi render component con và hiện giao diện fallback | Hiển thị `data-testid="error-boundary-fallback"` và nút tải lại / về trang chủ. |

