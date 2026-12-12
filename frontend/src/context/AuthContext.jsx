// src/context/AuthContext.jsx
import { useEffect, useState } from 'react';
import apiClient from '../services/apiClient';
import { AuthContext } from './auth';

function loadStoredUser() {
  const storages =
    sessionStorage.getItem('absa_token') && !localStorage.getItem('absa_token')
      ? [sessionStorage, localStorage]
      : [localStorage, sessionStorage];

  for (const storage of storages) {
    const saved = storage.getItem('absa_user');
    if (!saved) continue;
    try {
      return JSON.parse(saved);
    } catch {
      storage.removeItem('absa_user');
    }
  }
  return null;
}

function normalizeProfile(prev, profile) {
  const merged = { ...(prev || {}), ...profile };
  const fullName = profile.fullName ?? profile.full_name ?? prev?.fullName ?? prev?.full_name;
  const phoneNumber = profile.phoneNumber ?? profile.phone_number ?? prev?.phoneNumber ?? prev?.phone_number;
  const tenantId = profile.tenantId ?? profile.tenant_id ?? prev?.tenantId ?? prev?.tenant_id;
  const isActive = profile.is_active ?? profile.isActive ?? prev?.is_active ?? prev?.isActive;

  if (fullName !== undefined) {
    merged.fullName = fullName;
    merged.full_name = fullName;
  }
  if (phoneNumber !== undefined) {
    merged.phoneNumber = phoneNumber;
    merged.phone_number = phoneNumber;
  }
  if (tenantId !== undefined) {
    merged.tenantId = tenantId;
    merged.tenant_id = tenantId;
  }
  if (isActive !== undefined) {
    merged.isActive = isActive;
    merged.is_active = isActive;
  }
  return merged;
}

export function AuthProvider({ children }) {
  const [user, setUser] = useState(loadStoredUser);
  const [loading, setLoading] = useState(false);
  const [ready, setReady] = useState(() => !localStorage.getItem('absa_token'));

  // Đồng bộ profile từ /auth/me khi khởi động (role/is_active có thể đã đổi)
  useEffect(() => {
    if (!localStorage.getItem('absa_token')) return undefined;
    let cancelled = false;
    apiClient.get('/api/v1/auth/me')
      .then((profile) => {
        if (cancelled) return;
        if (profile.is_active === false) {
          localStorage.removeItem('absa_token');
          localStorage.removeItem('absa_refresh_token');
          localStorage.removeItem('absa_user');
          window.location.href = '/login?reason=disabled';
          return;
        }
        localStorage.setItem('absa_user', JSON.stringify(profile));
        setUser(profile);
      })
      .catch(() => {
        // 401 đã được apiClient xử lý (xóa phiên + về /login); lỗi mạng giữ dữ liệu cũ
      })
      .finally(() => { if (!cancelled) setReady(true); });
    return () => { cancelled = true; };
  }, []);

  // Đồng bộ user khi apiClient tự refresh token
  useEffect(() => {
    const sync = () => {
      const saved = localStorage.getItem('absa_user');
      if (saved) setUser(JSON.parse(saved));
    };
    window.addEventListener('absa:auth-updated', sync);
    return () => window.removeEventListener('absa:auth-updated', sync);
  }, []);

  // Lưu thông tin auth vào state + storage (Production chỉ dùng HttpOnly Cookie cho refresh_token)
  const saveAuth = (data, rememberMe = true) => {
    const targetStorage = rememberMe ? localStorage : sessionStorage;
    const otherStorage = rememberMe ? sessionStorage : localStorage;

    otherStorage.removeItem('absa_token');
    otherStorage.removeItem('absa_refresh_token');
    otherStorage.removeItem('absa_user');

    targetStorage.setItem('absa_token', data.access_token);
    if (!import.meta.env.PROD && data.refresh_token) {
      targetStorage.setItem('absa_refresh_token', data.refresh_token);
    } else {
      targetStorage.removeItem('absa_refresh_token');
    }
    targetStorage.setItem('absa_user', JSON.stringify(data.user));
    setUser(data.user);
  };

  const clearAuth = () => {
    for (const storage of [localStorage, sessionStorage]) {
      storage.removeItem('absa_token');
      storage.removeItem('absa_refresh_token');
      storage.removeItem('absa_user');
    }
    localStorage.removeItem('absa_notifications_data');
    localStorage.removeItem('absa_notifications_unread_count');
    setUser(null);
    setReady(true);
  };

  const redirectToLogin = () => {
    if (typeof window !== 'undefined' && window.location.pathname !== '/login') {
      window.history.replaceState({}, '', '/login');
      window.dispatchEvent(new PopStateEvent('popstate'));
    }
  };

  // P1-FE-02: Đồng bộ lại profile & trạng thái IsActive từ GET /api/v1/auth/me khi khởi động app
  useEffect(() => {
    const token = localStorage.getItem('absa_token') || sessionStorage.getItem('absa_token');
    if (!token) return;

    let cancelled = false;
    apiClient
      .get('/api/v1/auth/me')
      .then((profile) => {
        if (cancelled || !profile || typeof profile !== 'object' || Array.isArray(profile)) return;
        const hasIdentityFields = Boolean(
          profile.email || profile.role || profile.is_active !== undefined || profile.isActive !== undefined
        );
        if (!hasIdentityFields) return;

        const isActive = profile.is_active ?? profile.isActive;
        if (isActive === false) {
          clearAuth();
          redirectToLogin();
          return;
        }

        const useLocal = Boolean(localStorage.getItem('absa_token'));
        const activeStorage = useLocal ? localStorage : sessionStorage;
        const otherStorage = useLocal ? sessionStorage : localStorage;
        otherStorage.removeItem('absa_user');

        setUser((prev) => {
          const nextUser = normalizeProfile(prev, profile);
          activeStorage.setItem('absa_user', JSON.stringify(nextUser));
          return nextUser;
        });
      })
      .catch((err) => {
        if (cancelled) return;
        const status = err?.status;
        const remainingToken = localStorage.getItem('absa_token') || sessionStorage.getItem('absa_token');
        if (!remainingToken || status === 401 || status === 403 || status === 404) {
          clearAuth();
          redirectToLogin();
        }
      });

    return () => {
      cancelled = true;
    };
  }, []);

  // POST /api/v1/auth/login
  const login = async (email, password, rememberMe = true) => {
    setLoading(true);
    try {
      const data = await apiClient.post('/api/v1/auth/login', { email, password });
      saveAuth(data, rememberMe);
      return data;
    } finally {
      setLoading(false);
    }
  };

  // POST /api/v1/auth/register
  const register = async ({ email, password, fullName, phoneNumber }) => {
    setLoading(true);
    try {
      const data = await apiClient.post('/api/v1/auth/register', {
        email,
        password,
        full_name: fullName,
        phone_number: phoneNumber || null,
        role: 'STORE_MANAGER',
      });
      saveAuth(data);
      return data;
    } finally {
      setLoading(false);
    }
  };

  // POST /api/v1/auth/logout
  const logout = async () => {
    const refreshToken =
      localStorage.getItem('absa_refresh_token') ||
      sessionStorage.getItem('absa_refresh_token');
    apiClient.post('/api/v1/auth/logout', refreshToken ? { refresh_token: refreshToken } : {}).catch(() => {});
    clearAuth();
  };

  return (
    <AuthContext.Provider
      value={{ user, ready, loading, login, register, logout, isAuthenticated: !!user }}
    >
      {children}
    </AuthContext.Provider>
  );
}
