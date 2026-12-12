/**
 * Thiết lập môi trường kiểm thử FE trên RAM (jsdom) dùng chung cho toàn bộ các module.
 * Tự động dọn dẹp DOM, TanStack Query cache và bộ nhớ tạm sau mỗi ca kiểm thử để đảm bảo tính cô lập chuẩn ISO.
 */

import { beforeEach, afterEach, expect, vi } from 'vitest';
import { cleanup } from '@testing-library/react';
import { fallbackQueryClient } from '../src/lib/queryClient';

expect.extend({
  toBeInTheDocument(received) {
    const pass = Boolean(received && typeof received === 'object' && document.body.contains(received));
    return {
      pass,
      message: () => (pass ? 'expected element not to be in document' : 'expected element to be in document'),
    };
  },
});

if (typeof globalThis.ResizeObserver === 'undefined') {
  globalThis.ResizeObserver = class ResizeObserver {
    observe() {}
    unobserve() {}
    disconnect() {}
  };
}

if (typeof window !== 'undefined' && window.URL) {
  if (!window.URL.createObjectURL) {
    window.URL.createObjectURL = vi.fn(() => 'blob:mock-url');
  }
  if (!window.URL.revokeObjectURL) {
    window.URL.revokeObjectURL = vi.fn();
  }
}

if (typeof window !== 'undefined' && typeof window.alert !== 'function') {
  window.alert = () => {};
}

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  fallbackQueryClient.clear();
  vi.restoreAllMocks();
  globalThis.fetch = vi.fn(() =>
    Promise.resolve({ ok: true, status: 200, json: async () => ({}) })
  );
});

afterEach(() => {
  cleanup();
});
