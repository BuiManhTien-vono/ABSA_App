// src/services/apiClient.js
// Wrapper fetch với auto-inject Bearer Token, Single-flight Auto Refresh & HttpOnly Cookie support

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? '';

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

  getToken() {
    return localStorage.getItem('absa_token') || sessionStorage.getItem('absa_token');
  }

  getActiveStorage() {
    if (localStorage.getItem('absa_token')) return localStorage;
    if (sessionStorage.getItem('absa_token')) return sessionStorage;
    return localStorage;
  }

  clearSession() {
    for (const storage of [localStorage, sessionStorage]) {
      storage.removeItem('absa_token');
      storage.removeItem('absa_refresh_token');
      storage.removeItem('absa_user');
    }
  }

  async tryRefreshAccessToken() {
    if (this.refreshPromise) {
      return this.refreshPromise;
    }

    this.refreshPromise = (async () => {
      try {
        const devRefreshToken = !import.meta.env.PROD
          ? (localStorage.getItem('absa_refresh_token') || sessionStorage.getItem('absa_refresh_token'))
          : null;

        const resp = await fetch(`${this.baseUrl}/api/v1/auth/refresh-token`, {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(devRefreshToken ? { refresh_token: devRefreshToken } : {}),
        });

        if (!resp.ok) {
          return false;
        }

        const data = await resp.json();
        if (!data?.access_token) {
          return false;
        }

        const storage = this.getActiveStorage();
        storage.setItem('absa_token', data.access_token);
        if (!import.meta.env.PROD && data.refresh_token) {
          storage.setItem('absa_refresh_token', data.refresh_token);
        } else {
          storage.removeItem('absa_refresh_token');
        }
        if (data.user) {
          storage.setItem('absa_user', JSON.stringify(data.user));
        }
        return true;
      } catch {
        return false;
      } finally {
        this.refreshPromise = null;
      }
    })();

    return this.refreshPromise;
  }

  async request(path, options = {}, isRetry = false) {
    const isFormData = options.body instanceof FormData;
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
      ...options,
      credentials: 'include',
      headers,
      body,
    });

    const isAuthPublicEndpoint =
      path === '/api/v1/auth/login' ||
      path === '/api/v1/auth/register' ||
      path === '/api/v1/auth/refresh-token';

    if (response.status === 401 && token && !isAuthPublicEndpoint) {
      if (!isRetry) {
        const refreshed = await this.tryRefreshAccessToken();
        if (refreshed) {
          return this.request(path, options, true);
        }
      }

      this.clearSession();
      window.location.href = '/login?reason=expired';
      const expiredErr = new Error('Phiên đăng nhập hết hạn.');
      expiredErr.status = 401;
      throw expiredErr;
    }

    if (!response.ok) {
      const error = await response.json().catch(() => ({}));
      let msg = error.detail || error.message || error.title;
      if (!msg && error.errors && typeof error.errors === 'object') {
        msg = Object.values(error.errors).flat().join('; ');
      }
      const err = new Error(msg || `Lỗi ${response.status}`);
      err.status = response.status;
      throw err;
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

  patch(path, body, options = {}) {
    return this.request(path, {
      method: 'PATCH',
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
