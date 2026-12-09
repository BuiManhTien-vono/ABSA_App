// src/services/apiClient.js
// Wrapper fetch với auto-inject Bearer Token và xử lý lỗi 401

const API_BASE = import.meta.env.VITE_API_BASE_URL || 'http://localhost:5058';

export function buildQuery(params = {}) {
  const cleaned = {};
  Object.keys(params).forEach((key) => {
    const val = params[key];
    if (val !== undefined && val !== null && val !== '') {
      cleaned[key] = val;
    }
  });
  const queryString = new URLSearchParams(cleaned).toString();
  return queryString ? `?${queryString}` : '';
}

class ApiClient {
  constructor() {
    this.baseUrl = API_BASE;
    this.refreshPromise = null;
  }

  // Single-flight: concurrent 401s share one refresh call, so the rotated
  // refresh token is never reused (which would revoke the whole session).
  refreshAccessToken() {
    if (!this.refreshPromise) {
      this.refreshPromise = (async () => {
        const rt = localStorage.getItem('absa_refresh_token');
        if (!rt) throw new Error('Không có refresh token.');
        const res = await fetch(`${this.baseUrl}/api/v1/auth/refresh-token`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ refresh_token: rt }),
        });
        if (!res.ok) throw new Error('Làm mới phiên thất bại.');
        const data = await res.json();
        localStorage.setItem('absa_token', data.access_token);
        localStorage.setItem('absa_refresh_token', data.refresh_token);
        if (data.user) localStorage.setItem('absa_user', JSON.stringify(data.user));
        window.dispatchEvent(new Event('absa:auth-updated'));
      })().finally(() => {
        this.refreshPromise = null;
      });
    }
    return this.refreshPromise;
  }

  handleSessionExpired() {
    localStorage.removeItem('absa_token');
    localStorage.removeItem('absa_refresh_token');
    localStorage.removeItem('absa_user');
    window.location.href = '/login?reason=expired';
    return new Error('Phiên đăng nhập hết hạn.');
  }

  getToken() {
    return localStorage.getItem('absa_token');
  }

  async request(path, options = {}) {
    const isFormData = options.body instanceof FormData;
    const { _retried, ...fetchOptions } = options;
    const headers = { ...options.headers };

    if (!isFormData && !headers['Content-Type']) {
      headers['Content-Type'] = 'application/json';
    }

    const token = this.getToken();
    if (token) {
      headers['Authorization'] = `Bearer ${token}`;
    }

    let body = options.body;
    if (body && !isFormData && typeof body !== 'string') {
      body = JSON.stringify(body);
    }

    const response = await fetch(`${this.baseUrl}${path}`, {
      ...fetchOptions,
      headers,
      body,
    });

    // A 401 from a protected request means the saved session expired. Login
    // itself can legitimately return 401 for wrong credentials and must stay
    // on the form so its error can be displayed instead of forcing a reload.
    const noRefresh = ['/api/v1/auth/login', '/api/v1/auth/refresh-token', '/api/v1/auth/logout'];
    if (response.status === 401 && token && !noRefresh.includes(path)) {
      if (_retried) throw this.handleSessionExpired();
      try {
        await this.refreshAccessToken();
      } catch {
        throw this.handleSessionExpired();
      }
      return this.request(path, { ...options, _retried: true });
    }

    if (!response.ok) {
      const error = await response.json().catch(() => ({}));
      let msg = error.detail || error.message || error.title;
      if (!msg && error.errors && typeof error.errors === 'object') {
        msg = Object.values(error.errors).flat().join('; ');
      }
      throw new Error(msg || `Lỗi ${response.status}`);
    }

    if (options.responseType === 'blob') {
      return response.blob();
    }

    return response.json();
  }

  get(path, options = {}) {
    return this.request(path, { method: 'GET', ...options });
  }

  post(path, body, options = {}) {
    return this.request(path, {
      method: 'POST',
      body,
      ...options,
    });
  }

  put(path, body, options = {}) {
    return this.request(path, {
      method: 'PUT',
      body,
      ...options,
    });
  }

  delete(path, options = {}) {
    return this.request(path, { method: 'DELETE', ...options });
  }
}

const apiClient = new ApiClient();
export default apiClient;
