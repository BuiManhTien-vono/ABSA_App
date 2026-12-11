import apiClient, { buildQuery } from './apiClient';

export const userService = {
  getUsers: (params = {}, tenantId = null) =>
    apiClient.get(
      `/api/v1/users${buildQuery(params)}`,
      tenantId ? { headers: { 'X-Tenant-Id': tenantId } } : {}
    ),
  getUserById: (id, tenantId = null) =>
    apiClient.get(
      `/api/v1/users/${id}`,
      tenantId ? { headers: { 'X-Tenant-Id': tenantId } } : {}
    ),
  createUser: (data, tenantId = null) =>
    apiClient.post(
      '/api/v1/users',
      data,
      tenantId ? { headers: { 'X-Tenant-Id': tenantId } } : {}
    ),
  updateUser: (id, data, tenantId = null) =>
    apiClient.put(
      `/api/v1/users/${id}`,
      data,
      tenantId ? { headers: { 'X-Tenant-Id': tenantId } } : {}
    ),
  deleteUser: (id, tenantId = null) =>
    apiClient.delete(
      `/api/v1/users/${id}`,
      tenantId ? { headers: { 'X-Tenant-Id': tenantId } } : {}
    ),
  changePassword: (data) => apiClient.put('/api/v1/auth/change-password', data),
};

export default userService;
