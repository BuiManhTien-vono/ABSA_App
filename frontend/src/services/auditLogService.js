import apiClient, { buildQuery } from './apiClient';

export const auditLogService = {
  getAuditLogs: (params = {}) => apiClient.get(`/api/v1/audit-logs${buildQuery(params)}`),
};

export default auditLogService;
