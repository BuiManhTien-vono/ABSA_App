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

    const mePromise = page.waitForResponse(
      (res) => res.url().includes('/api/v1/auth/me') && res.status() === 200
    );
    await page.reload();
    await mePromise;
    await expect(page).toHaveURL(/\/overview/);
    await expect(page.getByText('HIGEN-ABSA 2.0 Studio')).toBeVisible();
  });

  test('[E2E-02] RBAC enforcement for CSKH_STAFF on /users, /tenants & Overview export controls', async ({ page }) => {
    await loginAs(page, 'cskh@higen.vn');

    await expect(page.getByLabel('Từ ngày xuất báo cáo')).toHaveCount(0);

    await page.goto('/users');
    await expect(page.getByTestId('forbidden-page')).toBeVisible();
    await expect(page.getByText(/403 FORBIDDEN/i)).toBeVisible();

    await page.goto('/tenants');
    await expect(page.getByTestId('forbidden-page')).toBeVisible();
  });

  test('[E2E-03] Upload test_reviews_sample.csv on Overview -> ViSoBERT ABSA breakdown & dashboard update', async ({ page }) => {
    await loginAs(page, 'admin@higen.vn');

    await page.getByRole('button', { name: /Phân tích File Excel Đánh giá/i }).click();

    const uploadPromise = page.waitForResponse(
      (res) => res.url().includes('/api/v1/inference/upload-excel') && res.request().method() === 'POST'
    );
    await page.locator('#excel-file-input').setInputFiles(SAMPLE_CSV_PATH);

    const uploadResponse = await uploadPromise;
    expect(uploadResponse.status()).toBe(200);

    const modal = page.locator('.excel-modal-card');
    await expect(modal.getByText('Tổng bình luận')).toBeVisible({ timeout: 45_000 });
    await expect(modal.getByText('Tích cực (POS)')).toBeVisible();
    await expect(modal.getByText('Tiêu cực (NEG)')).toBeVisible();
    await expect(modal.getByText(/Danh sách đánh giá & Khía cạnh bóc tách bởi AI/i)).toBeVisible();

    await page.getByRole('button', { name: /Cập nhật Dashboard Trang chủ/i }).click();
    await expect(modal).toBeHidden();
    await expect(page.getByText(/Top Từ Khóa & Vấn Đề Nổi Cộm/i)).toBeVisible();
  });

  test('[E2E-04] Filter negative reviews on ReviewFeedPage & send manual reply (200/201)', async ({ page }) => {
    page.on('dialog', (dialog) => dialog.accept().catch(() => {}));
    await loginAs(page, 'admin@higen.vn');
    await page.goto('/reviews');
    await expect(page).toHaveURL(/\/reviews/);

    const cards = page.locator('.review-card');
    const seedBtn = page.getByRole('button', { name: /Khởi Tạo Đánh Giá Mẫu/i });
    await page.waitForLoadState('networkidle');
    if ((await cards.count()) === 0 && (await seedBtn.isVisible())) {
      await seedBtn.click();
      await expect(cards.first()).toBeVisible({ timeout: 30_000 });
    }

    const sentimentSelect = page.locator('select.review-feed__filter-select').nth(2);
    await sentimentSelect.selectOption('NEG');

    const includeMixedCheckbox = page.locator('label:has-text("Bao gồm MIXED") input[type="checkbox"]');
    if (await includeMixedCheckbox.isVisible()) {
      await includeMixedCheckbox.check();
    }

    await expect(cards.first()).toBeVisible({ timeout: 15_000 });
    await cards.first().click();

    const replyBox = page.locator('.response-section__textarea');
    await expect(replyBox).toBeVisible();
    await replyBox.fill('Cảm ơn quý khách đã góp ý, shop xin hỗ trợ kiểm tra và đổi mới ngay (E2E Smoke).');

    const respondPromise = page.waitForResponse(
      (res) =>
        res.url().includes('/api/v1/reviews/') &&
        res.url().includes('/respond') &&
        res.request().method() === 'POST'
    );
    await page.getByRole('button', { name: /Gửi Phản hồi ngay/i }).click();

    const respondRes = await respondPromise;
    expect([200, 201]).toContain(respondRes.status());
  });

  test('[E2E-05] Ticket workflow OPEN -> IN_PROGRESS -> RESOLVED with resolution_notes persists across reload', async ({ page }) => {
    page.on('dialog', (dialog) => dialog.accept().catch(() => {}));
    await loginAs(page, 'admin@higen.vn');
    await page.goto('/tickets');
    await expect(page).toHaveURL(/\/tickets/);
    await page.waitForLoadState('networkidle');

    const openCards = page.locator('.kanban-column--open .kanban-card');
    const seedBtn = page.getByRole('button', { name: /Khởi tạo dữ liệu mẫu/i });
    if ((await openCards.count()) === 0 && (await seedBtn.isVisible())) {
      await seedBtn.click();
      await expect(page.locator('.kanban-card').first()).toBeVisible({ timeout: 30_000 });
    }

    const targetCard = (await openCards.count()) > 0
      ? openCards.first()
      : page.locator('.kanban-card').first();
    await expect(targetCard).toBeVisible();
    await targetCard.click();

    const statusUpdatePromise = page.waitForResponse(
      (res) => res.url().includes('/api/v1/tickets/') && res.url().includes('/status') && res.request().method() === 'PUT'
    );
    await page.getByRole('button', { name: 'IN_PROGRESS', exact: true }).click();
    expect((await statusUpdatePromise).status()).toBe(200);

    const commentPromise = page.waitForResponse(
      (res) => res.url().includes('/api/v1/tickets/') && res.url().includes('/comments') && res.request().method() === 'POST'
    );
    await page.getByPlaceholder('Thêm ghi chú trao đổi nội bộ...').fill('Kiểm tra chuyển trạng thái E2E');
    await page.getByRole('button', { name: 'Gửi', exact: true }).click();
    expect([200, 201]).toContain((await commentPromise).status());
    await expect(page.getByText('Kiểm tra chuyển trạng thái E2E')).toBeVisible();

    const resolvePromise = page.waitForResponse(
      (res) => res.url().includes('/api/v1/tickets/') && res.url().includes('/resolve') && res.request().method() === 'PUT'
    );
    await page.getByPlaceholder(/Ví dụ: Đã gọi điện xin lỗi khách hàng/i).fill('Đã đổi sản phẩm mới và tặng voucher E2E.');
    await page.getByRole('button', { name: /Xử lý & Đánh dấu Đã giải quyết/i }).click();
    expect((await resolvePromise).status()).toBe(200);
    await expect(page.locator('.modal-content')).toBeHidden({ timeout: 15_000 });

    await page.reload();
    await expect(page).toHaveURL(/\/tickets/);
    await page.getByRole('button', { name: /Đã giải quyết/i }).click();
    await expect(page.locator('.kanban-column--resolved .kanban-card').first()).toBeVisible();
  });
});
