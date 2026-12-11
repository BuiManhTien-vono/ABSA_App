import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test, expect } from '@playwright/test';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const SAMPLE_CSV_PATH = path.resolve(__dirname, '../../test_reviews_sample.csv');

async function loginAs(page, email, password = 'Password123!') {
  await page.goto('/login');
  await page.getByPlaceholder('Nhập email của bạn').fill(email);
  await page.getByPlaceholder('Nhập mật khẩu').fill(password);
  await page.getByRole('button', { name: 'Đăng nhập' }).click();
  await expect(page).toHaveURL(/\/overview/);
}

test.describe('HIGEN-ABSA 2.0 — E2E Smoke Suite (Playwright)', () => {
  test('[E2E-01] Login flow, Overview KPI load & session persistence across reload (/auth/me)', async ({ page }) => {
    await loginAs(page, 'admin@higen.vn');

    await expect(page.getByText('HIGEN-ABSA 2.0 Studio')).toBeVisible();
    await expect(page.getByText('Tỷ lệ Tích cực')).toBeVisible();

    await page.reload();
    await expect(page).toHaveURL(/\/overview/);
    await expect(page.getByText('HIGEN-ABSA 2.0 Studio')).toBeVisible();
  });

  test('[E2E-02] Connect page seed sample catalog, sync store & inspect reviews on /reviews', async ({ page }) => {
    await loginAs(page, 'admin@higen.vn');
    await page.goto('/connect');

    await expect(page.getByText('Quản lý Kết nối Gian hàng')).toBeVisible();

    const seedBtn = page.getByRole('button', { name: /Khởi tạo dữ liệu mẫu/i });
    if (await seedBtn.isVisible()) {
      await seedBtn.click();
      await page.waitForTimeout(1500);
    }

    await page.goto('/reviews');
    await expect(page).toHaveURL(/\/reviews/);
    await expect(page.locator('.review-card').first()).toBeVisible();
  });

  test('[E2E-03] Upload CSV in Excel modal -> ABSA summary & Word Cloud drill-down', async ({ page }) => {
    await loginAs(page, 'admin@higen.vn');

    await page.getByRole('button', { name: /Phân tích File Excel Đánh giá/i }).click();
    const fileInput = page.locator('input[type="file"]');
    await fileInput.setInputFiles(SAMPLE_CSV_PATH);

    await page.getByRole('button', { name: /Bắt đầu Phân tích/i }).click();
    await expect(page.getByText(/Hoàn tất phân tích/i)).toBeVisible({ timeout: 30_000 });

    await page.getByRole('button', { name: /Đóng/i }).click();
    await expect(page.getByText(/Từ khóa nổi bật/i)).toBeVisible();
  });

  test('[E2E-04] CSKH Tickets workflow -> open detail, post internal comment & resolve SLA', async ({ page }) => {
    await loginAs(page, 'admin@higen.vn');
    await page.goto('/tickets');

    const seedBtn = page.getByRole('button', { name: /Khởi tạo dữ liệu mẫu/i });
    const firstCard = page.locator('.kanban-card').first();
    if (!(await firstCard.isVisible()) && (await seedBtn.isVisible())) {
      await seedBtn.click();
    }

    await expect(firstCard).toBeVisible();
    await firstCard.click();

    const commentBox = page.getByPlaceholder('Thêm ghi chú trao đổi nội bộ...');
    await commentBox.fill('Đã kiểm tra đơn hàng qua Playwright Smoke E2E.');
    await commentBox.press('Enter');
    await expect(page.getByText('Đã kiểm tra đơn hàng qua Playwright Smoke E2E.')).toBeVisible();

    await page.getByPlaceholder(/Ví dụ: Đã gọi điện xin lỗi khách hàng/i).fill('Đã xử lý hoàn tiền E2E.');
    await page.getByRole('button', { name: /Xử lý & Đánh dấu Đã giải quyết/i }).click();
  });

  test('[E2E-05] RBAC enforcement for CSKH_STAFF on /users, /tenants & Overview export controls', async ({ page }) => {
    await loginAs(page, 'cskh@higen.vn');

    await expect(page.getByLabel('Từ ngày xuất báo cáo')).toHaveCount(0);

    await page.goto('/users');
    await expect(page.getByTestId('forbidden-page')).toBeVisible();
    await expect(page.getByText(/403 FORBIDDEN/i)).toBeVisible();

    await page.goto('/tenants');
    await expect(page.getByTestId('forbidden-page')).toBeVisible();
  });
});

