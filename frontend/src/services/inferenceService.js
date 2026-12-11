import apiClient, { buildQuery } from './apiClient';

export const inferenceService = {
  uploadExcel: (file, saveToDb = true, options = {}) => {
    const formData = new FormData();
    formData.append('file', file);
    const controller = new AbortController();
    const timeoutId = setTimeout(() => controller.abort(), 120000);
    const query = buildQuery({
      saveToDb,
      storeId: options.storeId || undefined,
      async: options.async ? 'true' : undefined,
    });
    return apiClient.post(`/api/v1/inference/upload-excel${query}`, formData, {
      signal: controller.signal,
    }).finally(() => clearTimeout(timeoutId));
  },
  getBatchJobStatus: (batchId) => apiClient.get(`/api/v1/inference/jobs/${batchId}`),
  downloadTemplate: () => {
    return apiClient.get('/api/v1/inference/excel-template', {
      responseType: 'blob',
    });
  },
  predictOne: (text) => apiClient.post('/predict', { text }),
  predictBatch: (texts) => apiClient.post('/predict/batch', { texts }),
  generateReply: (payload) => apiClient.post('/api/v1/inference/generate-reply', payload),
  submitFeedback: (payload) => apiClient.post('/api/v1/inference/feedback', payload),
  getFeedbackStats: () => apiClient.get('/api/v1/inference/feedback/stats'),
  exportFeedbackJsonl: (params = {}) =>
    apiClient.get(`/api/v1/inference/feedback/export-jsonl${buildQuery(params)}`, {
      responseType: 'blob',
    }),
  backfillKeywords: () => apiClient.post('/api/v1/inference/keywords/backfill', {}),
};

export default inferenceService;
