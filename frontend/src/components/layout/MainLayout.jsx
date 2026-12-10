import { useEffect } from 'react';
import { Outlet, useLocation } from 'react-router-dom';
import Sidebar from './Sidebar';
import TopBar from './TopBar';
import notificationService from '../../services/notificationService';
import './MainLayout.css';

const PAGE_TITLES = {
  '/overview': 'Tổng quan',
  '/products': 'Sản phẩm',
  '/reviews': 'Phản hồi',
  '/customers': 'Khách hàng',
  '/tickets': 'Ticket CSKH',
  '/templates': 'Mẫu & Quy tắc phản hồi',
  '/users': 'Quản lý người dùng',
  '/connect': 'Kết nối sàn',
  '/reports': 'Báo cáo',
  '/notifications': 'Thông báo',
  '/settings': 'Cài đặt',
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

  let title;
  if (location.pathname.match(/^\/products\/[^/]+\/[^/]+$/) || location.pathname.match(/^\/connect\/shopee\/[^/]+\/products\/[^/]+/)) {
    title = 'Chi tiết sản phẩm';
  } else if (location.pathname.match(/^\/products\/[^/]+$/)) {
    title = 'Sản phẩm theo sàn';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/categories\/[^/]+\/products/)) {
    title = 'Sản phẩm';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/categories/)) {
    title = 'Danh mục cửa hàng';
  } else if (location.pathname.match(/^\/connect\/shopee\/[^/]+\/products/)) {
    title = 'Sản phẩm';
  } else if (location.pathname === '/connect/shopee') {
    title = 'Cửa hàng Shopee';
  } else {
    title = PAGE_TITLES[location.pathname] || 'FeedbackAI';
  }

  return (
    <div className="main-wrapper">
      <Sidebar />
      <div className="content-wrapper">
        <TopBar title={title} />
        <main className={`page-content ${location.pathname === '/reviews' ? 'page-content--reviews' : ''} ${location.pathname === '/overview' ? 'page-content--overview' : ''}`}>
          <Outlet />
        </main>
      </div>
    </div>
  );
}
