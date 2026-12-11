import React from 'react';
import { BrowserRouter, Routes, Route, Navigate, Outlet } from 'react-router-dom';
import LoginPage from './pages/LoginPage';
import RegisterPage from './pages/RegisterPage';
import OverviewPage from './pages/OverviewPage';
import ProductsPage from './pages/ProductsPage';
import ApiStoreProductsPage from './pages/ApiStoreProductsPage';
import PlatformProductsPage from './pages/PlatformProductsPage';
import PlatformProductDetailPage from './pages/PlatformProductDetailPage';
import CustomersPage from './pages/CustomersPage';
import CustomerAnalysisPage from './pages/CustomerAnalysisPage';
import ReviewFeedPage from './pages/ReviewFeedPage';
import ConnectPage from './pages/ConnectPage';
import ShopeeStoresPage from './pages/ShopeeStoresPage';
import ShopeeCategoriesPage from './pages/ShopeeCategoriesPage';
import ShopeeCategoryProductsPage from './pages/ShopeeCategoryProductsPage';
import ShopeeProductDetailPage from './pages/ShopeeProductDetailPage';
import TemplatesPage from './pages/TemplatesPage';
import TicketsPage from './pages/TicketsPage';
import UsersPage from './pages/UsersPage';
import TenantsPage from './pages/TenantsPage';
import SettingsPage from './pages/SettingsPage';
import NotificationsPage from './pages/NotificationsPage';
import ForbiddenPage from './pages/ForbiddenPage';
import MainLayout from './components/layout/MainLayout';
import { AuthProvider } from './context/AuthContext';
import { useAuth } from './context/auth';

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
  return (
    <AuthProvider>
      <BrowserRouter>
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
              <Route path="/connect" element={<ConnectPage />} />
              <Route path="/connect/shopee" element={<ShopeeStoresPage />} />
              <Route path="/connect/shopee/:shopId/categories" element={<ShopeeCategoriesPage />} />
              <Route path="/connect/shopee/:shopId/categories/:categoryId/products" element={<ShopeeCategoryProductsPage />} />
              <Route path="/connect/shopee/:shopId/products/:productId" element={<ShopeeProductDetailPage />} />
              <Route path="/connect/shopee/:shopId/products" element={<ShopeeCategoryProductsPage />} />
              <Route path="/templates" element={<TemplatesPage />} />
              <Route path="/tickets" element={<TicketsPage />} />
              <Route
                path="/users"
                element={(
                  <RequireRole allowedRoles={['ADMIN', 'SUPER_ADMIN']}>
                    <UsersPage />
                  </RequireRole>
                )}
              />
              <Route
                path="/tenants"
                element={(
                  <RequireRole allowedRoles={['SUPER_ADMIN']}>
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
      </BrowserRouter>
    </AuthProvider>
  );
}
