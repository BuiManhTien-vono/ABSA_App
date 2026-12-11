// src/context/AuthContext.jsx
import { useState } from 'react';
import apiClient from '../services/apiClient';
import { AuthContext } from './auth';

function loadStoredUser() {
  for (const storage of [localStorage, sessionStorage]) {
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

export function AuthProvider({ children }) {
  const [user, setUser] = useState(loadStoredUser);
  const [loading, setLoading] = useState(false);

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
  };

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
      value={{ user, loading, login, register, logout, isAuthenticated: !!user }}
    >
      {children}
    </AuthContext.Provider>
  );
}
