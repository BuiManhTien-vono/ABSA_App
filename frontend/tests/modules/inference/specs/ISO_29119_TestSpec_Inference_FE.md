# Đặc tả Kiểm thử Frontend — Module Inference FE

- **Tiêu chuẩn áp dụng:** ISO/IEC/IEEE 29119-3 & ISO/IEC 25010:2023
- **Phạm vi mã nguồn:** `src/components/ExcelUploadModal.jsx`, `src/components/AiInsightCard.jsx`, `src/components/AspectMatrix.jsx`, `src/components/KeywordCloudWidget.jsx`, `src/services/inferenceService.js`
- **Cấu trúc 3 ngăn:** `specs/` · `fixtures/` · `suites/`

| Mã TC | Tên kịch bản | Kết quả mong đợi |
| :--- | :--- | :--- |
| **TC-FE-INF-01** | `ExcelUploadModal` từ chối định dạng không hợp lệ (`.pdf`) | Báo lỗi tiếng Việt và không gọi API upload. |
| **TC-FE-INF-02** | `ExcelUploadModal` upload CSV đồng bộ & hiển thị thống kê ABSA | Gửi `POST /api/v1/inference/upload-excel`, hiển thị tổng dòng, POS/NEU/NEG và top aspects. |
| **TC-FE-INF-03** | `ExcelUploadModal` Async Queue polling tiến độ | Khi bật checkbox async, poll `GET /api/v1/inference/jobs/{batchId}` tới khi `COMPLETED`. |
| **TC-FE-INF-04** | `AiInsightCard` hiển thị điểm nóng tiêu cực hoặc trạng thái an toàn | Hiển thị tên sản phẩm tiêu cực khi có `spikes` hoặc thông báo tích cực khi mảng rỗng. |
| **TC-FE-INF-05** | `AspectMatrix` gom nhóm 4 Macro Category và lọc theo thẻ nhóm | Cộng dồn lượt nhắc cho `PRODUCT`/`SHIPPING` và lọc danh sách pill khi click. |
| **TC-FE-INF-06** | `AspectMatrix` chọn khía cạnh con và xóa bộ lọc | Kích hoạt callback `onSelectAspect(key)` và `onSelectAspect(null)` khi xóa lọc. |
| **TC-FE-INF-07** | `KeywordCloudWidget` tải từ khóa và điều hướng `/reviews?keyword=...` | Tải danh sách từ khóa nổi bật và chuyển route khi click vào từ khóa. |

