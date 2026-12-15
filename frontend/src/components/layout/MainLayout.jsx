import { useEffect } from 'react';
import { Outlet, useLocation } from 'react-router-dom';
import Sidebar from './Sidebar';
import TopBar from './TopBar';
import notificationService from '../../services/notificationService';
import { GlobalFilterProvider } from '../../context/GlobalFilterContext';
import './MainLayout.css';

const PAGE_META = {
  '/overview': { group: 'Phân tích & Báo cáo', title: 'Tổng quan' },
  '/products': { group: 'Phân tích & Báo cáo', title: 'Sản phẩm' },
  '/reports': { group: 'Phân tích & Báo cáo', title: 'Báo cáo' },
  '/reviews': { group: 'Vận hành CSKH', title: 'Phản hồi (Feed)' },
  '/tickets': { group: 'Vận hành CSKH', title: 'Ticket CSKH' },
  '/customers': { group: 'Vận hành CSKH', title: 'Khách hàng' },
  '/templates': { group: 'Kênh bán & Tự động', title: 'Mẫu & Quy tắc phản hồi' },
  '/connect': { group: 'Kênh bán & Tự động', title: 'Kết nối sàn' },
  '/users': { group: 'Hệ thống & Quản trị', title: 'Quản lý User' },
  '/audit-logs': { group: 'Hệ thống & Quản trị', title: 'Nhật ký hệ thống' },
  '/tenants': { group: 'Hệ thống & Quản trị', title: 'Quản lý Tenant' },
  '/settings': { group: 'Hệ thống & Quản trị', title: 'Cài đặt' },
  '/notifications': { group: 'Hệ thống & Quản trị', title: 'Thông báo' },
  '/403': { group: '', title: 'Không có quyền truy cập' },
};

export default function MainLayout() {
  const location = useLocation();

  useEffect(() => {
    notificationService.syncFromServer();
    notificationService.startRealtime();
    return () => {
      notificationService.stopRealtime();
    };
  }, []);

  let group = '';
  let title;
  if (
    location.pathname.match(/^\/products\/store\/[^/]+\/[^/]+$/)
    || location.pathname.match(/^\/products\/[^/]+\/[^/]+$/)
    || location.pathname.match(/^\/connect\/shopee\/[^/]+\/products\/[^/]+/)
  ) {
    group = 'Phân tích & Báo cáo';
    title = 'Chi tiết sản phẩm';
  } else if (location.pathname.match(/^\/products\/[^/]+$/)) {
    group = 'Phân tích & Báo cáo';
    title = 'Sản phẩm theo sàn';
  } else if (location.pathname.match(/^\/customers\/[^/]+\/analysis$/)) {
    group = 'Vận hành CSKH';
    title = 'Phân tích khách hàng';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/categories\/[^/]+\/products/)) {
    group = 'Kênh bán & Tự động';
    title = 'Sản phẩm';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/categories/)) {
    group = 'Kênh bán & Tự động';
    title = 'Danh mục cửa hàng';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/products/)) {
    group = 'Kênh bán & Tự động';
    title = 'Sản phẩm';
  } else if (location.pathname === '/connect/shopee') {
    group = 'Kênh bán & Tự động';
    title = 'Cửa hàng Shopee';
  } else {
    const meta = PAGE_META[location.pathname];
    group = meta?.group || '';
    title = meta?.title || 'HIGEN-ABSA';
  }

  return (
    <GlobalFilterProvider>
      <div className="main-wrapper">
        <Sidebar />
        <div className="content-wrapper">
          <TopBar group={group} title={title} />
          <main className={`page-content ${location.pathname === '/reviews' ? 'page-content--reviews' : ''} ${location.pathname === '/overview' ? 'page-content--overview' : ''}`}>
            <Outlet />
          </main>
        </div>
      </div>
    </GlobalFilterProvider>
  );
}
