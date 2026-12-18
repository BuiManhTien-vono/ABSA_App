import { createContext, useContext } from 'react';

export const AuthContext = createContext(null);

export const ROUTE_ROLES = {
  '/connect': ['SUPER_ADMIN', 'ADMIN', 'STORE_MANAGER'],
  '/templates': ['SUPER_ADMIN', 'ADMIN', 'STORE_MANAGER'],
  '/users': ['SUPER_ADMIN', 'ADMIN'],
  '/audit-logs': ['SUPER_ADMIN', 'ADMIN'],
  '/tenants': ['SUPER_ADMIN'],
};

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used within an AuthProvider');
  return context;
}
