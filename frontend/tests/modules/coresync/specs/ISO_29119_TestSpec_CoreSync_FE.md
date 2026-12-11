# Đặc tả Kiểm thử Frontend — Module CoreSync FE

- **Tiêu chuẩn áp dụng:** ISO/IEC/IEEE 29119-3 & ISO/IEC 25010:2023
- **Phạm vi mã nguồn:** `src/pages/ConnectPage.jsx`, `src/pages/ProductsPage.jsx`, `src/pages/CustomersPage.jsx`, `src/services/storeService.js`, `src/services/productService.js`, `src/services/customerService.js`
- **Cấu trúc 3 ngăn:** `specs/` · `fixtures/` · `suites/`

| Mã TC | Tên kịch bản | Kết quả mong đợi |
| :--- | :--- | :--- |
| **TC-FE-CS-01** | `ConnectPage` tải dữ liệu thật và không ghi mock vào `localStorage` | Gọi `GET /api/v1/stores/platforms` và `GET /api/v1/stores`, không tồn tại key `connectedPlatforms` hay `mockApiStores`. |
| **TC-FE-CS-02** | `ConnectPage` Empty State & Seed SQL Server | Hiển thị `"Khởi tạo dữ liệu mẫu"` và gọi `POST /api/v1/sample-data/seed-catalog` khi bấm. |
| **TC-FE-CS-03** | `ConnectPage` kết nối gian hàng mới qua Modal | Gửi `POST /api/v1/stores` với payload `snake_case` (`platform_id`, `store_name`, `store_code_on_platform`). |
| **TC-FE-CS-04** | `ConnectPage` đồng bộ gian hàng thủ công | Bấm nút `"Đồng bộ ngay"` gọi `POST /api/v1/stores/{id}/sync`. |
| **TC-FE-CS-05** | `ProductsPage` hiển thị danh mục sàn và sản phẩm | Gọi API thật và hiển thị nhóm sàn cùng thẻ sản phẩm, SKU, điểm trung bình. |
| **TC-FE-CS-06** | `ProductsPage` Empty State | Khi DB rỗng, hiển thị `products-empty-state` và nút `"Khởi tạo dữ liệu mẫu"`. |
| **TC-FE-CS-07** | `CustomersPage` hiển thị khách hàng VIP và Bomber | Hiển thị đúng tên khách hàng, số lượng đánh giá và bộ đếm thống kê VIP / Bomber. |
| **TC-FE-CS-08** | `CustomersPage` đổi `RiskLevel` bằng `PATCH` | Gửi `PATCH /api/v1/customers/{id}/risk-level` với body `{ risk_level: 'VIP' }`. |

