import apiClient, { buildQuery } from './apiClient';

export const storeService = {
  getPlatforms: () => apiClient.get('/api/v1/stores/platforms'),
  getStores: (params = {}) => apiClient.get(`/api/v1/stores${buildQuery(params)}`),
  getStoreById: (id) => apiClient.get(`/api/v1/stores/${id}`),
  createStore: (data) => apiClient.post('/api/v1/stores', data),
  updateStore: (id, data) => apiClient.put(`/api/v1/stores/${id}`, data),
  deleteStore: (id) => apiClient.delete(`/api/v1/stores/${id}`),
  syncStore: (id) => apiClient.post(`/api/v1/stores/${id}/sync`),
  createMockLazadaStore: () => apiClient.post('/api/v1/stores/seed-mock-lazada'),
  seedSampleCatalog: (params = {}) => apiClient.post(`/api/v1/sample-data/seed-catalog${buildQuery(params)}`),
};

export default storeService;
