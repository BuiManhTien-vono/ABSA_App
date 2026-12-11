import apiClient from './apiClient';

export const tenantService = {
  getTenants: () => apiClient.get('/api/v1/tenants'),
  createTenant: (data) => apiClient.post('/api/v1/tenants', data),
  updateTenant: (id, data) => apiClient.put(`/api/v1/tenants/${id}`, data),
};

export default tenantService;

