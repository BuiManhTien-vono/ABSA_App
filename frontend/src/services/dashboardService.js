import apiClient from './apiClient';

function cleanParams(params = {}) {
  const sp = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v));
  });
  return sp.toString();
}

export const dashboardService = {
  getKpi: (params = {}) => {
    const query = cleanParams(params);
    return apiClient.get(`/api/v1/dashboard/kpi${query ? `?${query}` : ''}`);
  },
  getSentimentTrend: (params = {}) => {
    const query = cleanParams(params);
    return apiClient.get(`/api/v1/dashboard/sentiment-trend${query ? `?${query}` : ''}`);
  },
  getPlatformDistribution: (params = {}) => {
    const query = cleanParams(params);
    return apiClient.get(`/api/v1/dashboard/platform-distribution${query ? `?${query}` : ''}`);
  },
  getNegativeSpikes: (days = 7, storeId = null, extra = {}) => {
    const query = cleanParams({ days, storeId, ...extra });
    return apiClient.get(`/api/v1/dashboard/negative-spikes?${query}`);
  },
  getRecentReviews: (count = 10, storeId = null, extra = {}) => {
    const query = cleanParams({ count, storeId, ...extra });
    return apiClient.get(`/api/v1/dashboard/recent-reviews?${query}`);
  },
  getAspectSummary: (storeId = null, extra = {}) => {
    const query = cleanParams({ storeId, ...extra });
    return apiClient.get(`/api/v1/dashboard/aspect-summary${query ? `?${query}` : ''}`);
  },
};

export default dashboardService;
