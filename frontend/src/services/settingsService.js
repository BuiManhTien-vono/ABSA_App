import apiClient from './apiClient';

export const settingsService = {
  getTenantSettings: () => apiClient.get('/api/v1/settings/tenant'),
  updateTenantSettings: (payload) => apiClient.put('/api/v1/settings/tenant', payload),
  testWebhook: () => apiClient.post('/api/v1/settings/test-webhook', {}),
  testWeeklyDigest: () => apiClient.post('/api/v1/settings/test-weekly-digest', {}),
  getActiveSessions: () => apiClient.get('/api/v1/auth/sessions'),
  revokeSession: (sessionId) => apiClient.delete(`/api/v1/auth/sessions/${sessionId}`),
};

export default settingsService;
