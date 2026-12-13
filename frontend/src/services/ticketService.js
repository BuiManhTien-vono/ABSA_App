import apiClient, { buildQuery } from './apiClient';

export const ticketService = {
  getTickets: (params = {}) => apiClient.get(`/api/v1/tickets${buildQuery(params)}`),
  getTicketById: (id) => apiClient.get(`/api/v1/tickets/${id}`),
  createTicket: (data) => apiClient.post('/api/v1/tickets', data),
  assignTicket: (id, userId) => apiClient.put(`/api/v1/tickets/${id}/assign`, { user_id: userId }),
  updateStatus: (id, status) => apiClient.put(`/api/v1/tickets/${id}/status`, { status }),
  resolveTicket: (id, resolutionNotes) => apiClient.put(`/api/v1/tickets/${id}/resolve`, { resolution_notes: resolutionNotes }),
  getStats: (params = {}) => apiClient.get(`/api/v1/tickets/stats${buildQuery(params)}`),
  getComments: (id) => apiClient.get(`/api/v1/tickets/${id}/comments`),
  addComment: (id, payload) => apiClient.post(`/api/v1/tickets/${id}/comments`, payload),
};

export default ticketService;
