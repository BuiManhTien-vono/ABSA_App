import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, fireEvent, waitFor } from '@testing-library/react';
import { Route, Routes } from 'react-router-dom';
import ExcelUploadModal from '../../../../src/components/ExcelUploadModal';
import AiInsightCard from '../../../../src/components/AiInsightCard';
import AspectMatrix from '../../../../src/components/AspectMatrix';
import KeywordCloudWidget from '../../../../src/components/KeywordCloudWidget';
import {
  renderWithInferenceRouter,
  buildSampleExcelResult,
  mockInferenceFetch,
} from '../fixtures/inferenceTestUtils';

describe('Inference FE — ExcelUploadModal, AiInsightCard, AspectMatrix & KeywordCloud', () => {
  beforeEach(() => {
    localStorage.setItem('absa_token', 'valid-token');
  });

  it('[TC-FE-INF-01] ExcelUploadModal từ chối file .pdf không hợp lệ mà không gọi API', async () => {
    const fetchMock = mockInferenceFetch(() => Promise.resolve({ ok: true, status: 200, json: async () => ({}) }));

    const { container } = renderWithInferenceRouter(
      <ExcelUploadModal isOpen onClose={() => {}} />
    );

    const input = container.querySelector('#excel-file-input');
    const badFile = new File(['dummy'], 'malicious.pdf', { type: 'application/pdf' });
    fireEvent.change(input, { target: { files: [badFile] } });

    await waitFor(() => {
      expect(screen.getByText(/Vui lòng chọn file Excel/i)).toBeTruthy();
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('[TC-FE-INF-02] ExcelUploadModal upload CSV đồng bộ và hiển thị kết quả phân tích ViSoBERT ABSA', async () => {
    const sample = buildSampleExcelResult();
    const onSuccess = vi.fn();

    mockInferenceFetch(() =>
      Promise.resolve({ ok: true, status: 200, json: async () => sample })
    );

    const { container } = renderWithInferenceRouter(
      <ExcelUploadModal isOpen onClose={() => {}} onSuccess={onSuccess} />
    );

    const input = container.querySelector('#excel-file-input');
    const csvFile = new File(['content,rating\nNghe hay,5'], 'reviews.csv', { type: 'text/csv' });
    fireEvent.change(input, { target: { files: [csvFile] } });

    await waitFor(() => {
      expect(screen.getByText('Tổng bình luận')).toBeTruthy();
      expect(screen.getByText(/2 \(66.7%\)/)).toBeTruthy();
      expect(screen.getByText('Nghe hay pin trâu')).toBeTruthy();
      expect(onSuccess).toHaveBeenCalledTimes(1);
    });
  });

  it('[TC-FE-INF-03] ExcelUploadModal chế độ Async Queue polling /api/v1/inference/jobs/{batchId} tới COMPLETED', async () => {
    const sample = buildSampleExcelResult();
    let pollCalls = 0;

    mockInferenceFetch((url) => {
      if (String(url).includes('/api/v1/inference/jobs/batch-123')) {
        pollCalls++;
        return Promise.resolve({
          ok: true,
          status: 200,
          json: async () => ({ ...sample, batch_id: 'batch-123', status: 'COMPLETED' }),
        });
      }
      return Promise.resolve({
        ok: true,
        status: 202,
        json: async () => ({ batch_id: 'batch-123', status: 'PROCESSING', total_rows: 3, processed_rows: 0 }),
      });
    });

    const { container } = renderWithInferenceRouter(
      <ExcelUploadModal isOpen onClose={() => {}} />
    );

    const asyncCheckbox = screen.getByRole('checkbox');
    fireEvent.click(asyncCheckbox);

    const input = container.querySelector('#excel-file-input');
    const csvFile = new File(['content,rating\nNghe hay,5'], 'large.csv', { type: 'text/csv' });
    fireEvent.change(input, { target: { files: [csvFile] } });

    await waitFor(() => {
      expect(pollCalls).toBeGreaterThanOrEqual(1);
      expect(screen.getByText('Tổng bình luận')).toBeTruthy();
    }, { timeout: 5000 });
  });

  it('[TC-FE-INF-04] AiInsightCard hiển thị danh sách sản phẩm tiêu cực và thông báo khi rỗng', () => {
    const { rerender } = renderWithInferenceRouter(
      <AiInsightCard
        spikes={[{ productId: 'p1', productName: 'Tai Nghe A1', negCount: 9, negPercent: 75 }]}
      />
    );
    expect(screen.getByText('Tai Nghe A1')).toBeTruthy();
    expect(screen.getByText(/9 đánh giá NEG/)).toBeTruthy();

    rerender(<AiInsightCard spikes={[]} />);
    expect(screen.getByText(/chưa phát hiện điểm sụt giảm bất thường/i)).toBeTruthy();
  });

  it('[TC-FE-INF-05] AspectMatrix gom nhóm Macro Category và lọc theo nhóm khi click', () => {
    const sample = buildSampleExcelResult();
    renderWithInferenceRouter(
      <AspectMatrix topAspects={sample.top_aspects} selectedAspect={null} onSelectAspect={() => {}} />
    );

    expect(screen.getByText('3 lượt nhắc')).toBeTruthy();
    expect(screen.getByText('2 lượt nhắc')).toBeTruthy();

    fireEvent.click(screen.getByText('Vận chuyển'));
    expect(screen.getByText(/Khía cạnh chi tiết thuộc nhóm Vận chuyển/)).toBeTruthy();
  });

  it('[TC-FE-INF-06] AspectMatrix gọi onSelectAspect khi chọn khía cạnh và xóa bộ lọc', () => {
    const sample = buildSampleExcelResult();
    const onSelect = vi.fn();

    renderWithInferenceRouter(
      <AspectMatrix topAspects={sample.top_aspects} selectedAspect="Product_Quality" onSelectAspect={onSelect} />
    );

    fireEvent.click(screen.getByRole('button', { name: /Product_Quality/i }));
    expect(onSelect).toHaveBeenCalledWith(null);

    fireEvent.click(screen.getByRole('button', { name: /Xóa bộ lọc khía cạnh/i }));
    expect(onSelect).toHaveBeenCalledWith(null);
  });

  it('[TC-FE-INF-07] KeywordCloudWidget tải từ khóa và điều hướng tới /reviews?keyword=... khi click', async () => {
    mockInferenceFetch(() =>
      Promise.resolve({
        ok: true,
        status: 200,
        json: async () => [
          { keyword: 'bung chỉ', occurrence_count: 14, avg_weight: 1.42, negative_ratio: 0.93, dominant_sentiment: 'NEG' },
          { keyword: 'móp hộp', occurrence_count: 8, avg_weight: 1.30, negative_ratio: 1.0, dominant_sentiment: 'NEG' },
        ],
      })
    );

    renderWithInferenceRouter(
      <Routes>
        <Route path="/overview" element={<KeywordCloudWidget />} />
        <Route path="/reviews" element={<div>Review Feed Filtered</div>} />
      </Routes>,
      { initialEntries: ['/overview'] }
    );

    await waitFor(() => {
      expect(screen.getByText('bung chỉ')).toBeTruthy();
      expect(screen.getByText('móp hộp')).toBeTruthy();
    });

    fireEvent.click(screen.getByText('bung chỉ'));
    await waitFor(() => {
      expect(screen.getByText('Review Feed Filtered')).toBeTruthy();
    });
  });
});
