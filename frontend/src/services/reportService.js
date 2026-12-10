import apiClient, { buildQuery } from './apiClient';

export const reportService = {
  getKeywords: (params = {}) => apiClient.get(`/api/v1/reports/keywords${buildQuery(params)}`),

  async downloadExport(format = 'xlsx', params = {}) {
    const query = buildQuery({ format, ...params });
    const blob = await apiClient.get(`/api/v1/reports/export${query}`, { responseType: 'blob' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `higen_absa_report_${new Date().toISOString().slice(0, 10)}.${format}`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  },
};

export default reportService;

