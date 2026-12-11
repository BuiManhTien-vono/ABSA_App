import React from 'react';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { vi } from 'vitest';

export function renderWithInferenceRouter(ui, { initialEntries = ['/overview'] } = {}) {
  return render(<MemoryRouter initialEntries={initialEntries}>{ui}</MemoryRouter>);
}

export function buildSampleExcelResult() {
  return {
    file_name: 'sample.csv',
    total_rows: 3,
    processed_rows: 3,
    positive_count: 2,
    neutral_count: 0,
    negative_count: 1,
    positive_percentage: 66.7,
    neutral_percentage: 0,
    negative_percentage: 33.3,
    top_aspects: [
      {
        macro_category: 'PRODUCT',
        micro_aspect: 'Product_Quality',
        total_mentions: 3,
        positive_mentions: 2,
        neutral_mentions: 0,
        negative_mentions: 1,
      },
      {
        macro_category: 'SHIPPING',
        micro_aspect: 'Packaging',
        total_mentions: 2,
        positive_mentions: 1,
        neutral_mentions: 0,
        negative_mentions: 1,
      },
    ],
    reviews: [
      {
        row_index: 1,
        product_name: 'Tai nghe Bluetooth',
        customer_name: 'An',
        comment_text: 'Nghe hay pin trâu',
        overall_sentiment: 'POS',
        aspect_sentiments: [{ macro: 'PRODUCT', micro: 'Product_Quality', sentiment: 'POS' }],
      },
    ],
  };
}

export function mockInferenceFetch(handler) {
  const fn = vi.fn(handler);
  globalThis.fetch = fn;
  return fn;
}

