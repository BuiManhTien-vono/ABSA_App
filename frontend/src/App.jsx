import React, { lazy, Suspense, useState } from 'react';
import { BrowserRouter, Routes, Route, Navigate, Outlet } from 'react-router-dom';
import { QueryClientProvider } from '@tanstack/react-query';
import LoginPage from './pages/LoginPage';
import ForbiddenPage from './pages/ForbiddenPage';
import ErrorBoundary from './components/common/ErrorBoundary';
import { createAppQueryClient } from './lib/queryClient';
import { AuthProvider } from './context/AuthContext';
import { ROUTE_ROLES, useAuth } from './context/auth';

const MainLayout = lazy(() => import('./components/layout/MainLayout'));
const RegisterPage = lazy(() => import('./pages/RegisterPage'));
const OverviewPage = lazy(() => import('./pages/OverviewPage'));
const ProductsPage = lazy(() => import('./pages/ProductsPage'));
const ApiStoreProductsPage = lazy(() => import('./pages/ApiStoreProductsPage'));
const PlatformProductsPage = lazy(() => import('./pages/PlatformProductsPage'));
const PlatformProductDetailPage = lazy(() => import('./pages/PlatformProductDetailPage'));
const CustomersPage = lazy(() => import('./pages/CustomersPage'));
const CustomerAnalysisPage = lazy(() => import('./pages/CustomerAnalysisPage'));
const ReviewFeedPage = lazy(() => import('./pages/ReviewFeedPage'));
const ConnectPage = lazy(() => import('./pages/ConnectPage'));
const ShopeeStoresPage = lazy(() => import('./pages/ShopeeStoresPage'));
const ShopeeCategoriesPage = lazy(() => import('./pages/ShopeeCategoriesPage'));
const ShopeeCategoryProductsPage = lazy(() => import('./pages/ShopeeCategoryProductsPage'));
const ShopeeProductDetailPage = lazy(() => import('./pages/ShopeeProductDetailPage'));
const TemplatesPage = lazy(() => import('./pages/TemplatesPage'));
const TicketsPage = lazy(() => import('./pages/TicketsPage'));
const UsersPage = lazy(() => import('./pages/UsersPage'));
const TenantsPage = lazy(() => import('./pages/TenantsPage'));
const AuditLogsPage = lazy(() => import('./pages/AuditLogsPage'));
const SettingsPage = lazy(() => import('./pages/SettingsPage'));
const NotificationsPage = lazy(() => import('./pages/NotificationsPage'));

function PageLoader() {
  return (
    <div style={{ padding: 48, textAlign: 'center', color: '#64748b', fontSize: 14 }}>
      Đang tải giao diện...
    </div>
  );
}

function RequireAuth() {
  const { user } = useAuth();
  const token = localStorage.getItem('absa_token') || sessionStorage.getItem('absa_token');

  if (!user && !token) {
    return <Navigate to="/login" replace />;
  }

  return <Outlet />;
}

function RequireRole({ allowedRoles, children }) {
  const { user } = useAuth();
  if (!user || !allowedRoles.includes(user.role)) {
    return <ForbiddenPage />;
  }
  return children;
}

function FallbackRoute() {
  const token = localStorage.getItem('absa_token') || sessionStorage.getItem('absa_token');
  const user = localStorage.getItem('absa_user') || sessionStorage.getItem('absa_user');
  if (token || user) {
    return <Navigate to="/overview" replace />;
  }
  return <Navigate to="/login" replace />;
}

export default function App() {
  const [queryClient] = useState(() => createAppQueryClient());

  return (
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <AuthProvider>
          <BrowserRouter>
            <Suspense fallback={<PageLoader />}>
              <Routes>
                <Route path="/" element={<Navigate to="/overview" replace />} />
                <Route path="/login" element={<LoginPage />} />
                <Route path="/register" element={<RegisterPage />} />
                <Route element={<RequireAuth />}>
                  <Route element={<MainLayout />}>
                    <Route path="/overview" element={<OverviewPage />} />
                    <Route path="/products" element={<ProductsPage />} />
                    <Route path="/products/store/:storeId" element={<ApiStoreProductsPage />} />
                    <Route path="/products/store/:storeId/:productId" element={<ApiStoreProductsPage />} />
                    <Route path="/products/:platformCode" element={<PlatformProductsPage />} />
                    <Route path="/products/:platformCode/:id" element={<PlatformProductDetailPage />} />
                    <Route path="/customers" element={<CustomersPage />} />
                    <Route path="/customers/:id/analysis" element={<CustomerAnalysisPage />} />
                    <Route path="/reviews" element={<ReviewFeedPage />} />
                    <Route
                      path="/connect"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ConnectPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/connect/shopee"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ShopeeStoresPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/connect/shopee/:shopId/categories"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ShopeeCategoriesPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/connect/shopee/:shopId/categories/:categoryId/products"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ShopeeCategoryProductsPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/connect/shopee/:shopId/products/:productId"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ShopeeProductDetailPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/connect/shopee/:shopId/products"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/connect']}>
                          <ShopeeCategoryProductsPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/templates"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/templates']}>
                          <TemplatesPage />
                        </RequireRole>
                      )}
                    />
                    <Route path="/tickets" element={<TicketsPage />} />
                    <Route
                      path="/users"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/users']}>
                          <UsersPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/audit-logs"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/audit-logs']}>
                          <AuditLogsPage />
                        </RequireRole>
                      )}
                    />
                    <Route
                      path="/tenants"
                      element={(
                        <RequireRole allowedRoles={ROUTE_ROLES['/tenants']}>
                          <TenantsPage />
                        </RequireRole>
                      )}
                    />
                    <Route path="/settings" element={<SettingsPage />} />
                    <Route path="/notifications" element={<NotificationsPage />} />
                    <Route path="/403" element={<ForbiddenPage />} />
                    <Route path="/reports" element={<Navigate to="/overview" replace />} />
                  </Route>
                </Route>
                <Route path="*" element={<FallbackRoute />} />
              </Routes>
            </Suspense>
          </BrowserRouter>
        </AuthProvider>
      </QueryClientProvider>
    </ErrorBoundary>
  );
}
