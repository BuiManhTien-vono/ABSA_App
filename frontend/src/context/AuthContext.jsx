// src/context/AuthContext.jsx
import { useEffect, useState } from 'react';
import apiClient from '../services/apiClient';
import { AuthContext } from './auth';

export function AuthProvider({ children }) {
  const [user, setUser] = useState(() => {
    const saved = localStorage.getItem('absa_user');
    return saved ? JSON.parse(saved) : null;
  });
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

  // Lưu thông tin auth vào state + localStorage
  const saveAuth = (data) => {
    // Backend trả về snake_case: access_token, refresh_token, user
    localStorage.setItem('absa_token', data.access_token);
    localStorage.setItem('absa_refresh_token', data.refresh_token);
    localStorage.setItem('absa_user', JSON.stringify(data.user));
    setUser(data.user);
  };

  const clearAuth = () => {
    localStorage.removeItem('absa_token');
    localStorage.removeItem('absa_refresh_token');
    localStorage.removeItem('absa_user');
    setUser(null);
    setReady(true);
  };

  // POST /api/v1/auth/login
  const login = async (email, password) => {
    setLoading(true);
    try {
      const data = await apiClient.post('/api/v1/auth/login', { email, password });
      saveAuth(data);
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
    const refreshToken = localStorage.getItem('absa_refresh_token');
    if (refreshToken) {
      apiClient.post('/api/v1/auth/logout', { refresh_token: refreshToken }).catch(() => {});
    }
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
