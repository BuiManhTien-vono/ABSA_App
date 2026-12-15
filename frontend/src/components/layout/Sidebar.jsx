import { NavLink, useNavigate, Link } from 'react-router-dom';
import {
  Building2,
  FileText,
  Headphones,
  LayoutDashboard,
  Link2,
  LogOut,
  MessageSquare,
  Package,
  Settings,
  Shield,
  ShieldCheck,
  Sparkles,
  Users,
} from 'lucide-react';
import { ROUTE_ROLES, useAuth } from '../../context/auth';
import { useAppQuery } from '../../lib/queryClient';
import storeService from '../../services/storeService';
import ticketService from '../../services/ticketService';
import './Sidebar.css';

const NAV_GROUPS = [
  {
    label: 'Phân tích & Báo cáo',
    items: [
      { to: '/overview', label: 'Tổng quan', icon: LayoutDashboard },
      { to: '/products', label: 'Sản phẩm', icon: Package },
    ],
  },
  {
    label: 'Vận hành CSKH',
    items: [
      { to: '/reviews', label: 'Phản hồi (Feed)', icon: MessageSquare },
      { to: '/tickets', label: 'Ticket CSKH', icon: Headphones, showOpenTicketsBadge: true },
      { to: '/customers', label: 'Khách hàng', icon: Users },
    ],
  },
  {
    label: 'Kênh bán & Tự động',
    items: [
      { to: '/templates', label: 'Mẫu & Quy tắc', icon: FileText },
      { to: '/connect', label: 'Kết nối sàn', icon: Link2, showConnectionDot: true },
    ],
  },
  {
    label: 'Hệ thống & Quản trị',
    items: [
      { to: '/users', label: 'Quản lý User', icon: Shield, roles: ['ADMIN', 'SUPER_ADMIN'] },
      { to: '/audit-logs', label: 'Nhật ký Hệ thống', icon: ShieldCheck, roles: ['ADMIN', 'SUPER_ADMIN'] },
      { to: '/tenants', label: 'Quản lý Tenant', icon: Building2, roles: ['SUPER_ADMIN'] },
      { to: '/settings', label: 'Cài đặt', icon: Settings },
    ],
  },
];

const ROLE_LABELS = {
  SUPER_ADMIN: 'Quản trị nền tảng',
  ADMIN: 'Quản trị viên',
  STORE_MANAGER: 'Quản lý cửa hàng',
  CSKH_STAFF: 'Nhân viên CSKH',
  USER: 'Thành viên',
};

function getInitials(name) {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(-2)
    .map((part) => part.charAt(0).toUpperCase())
    .join('');
}

export default function Sidebar() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();

  const handleLogout = async () => {
    try {
      await logout();
    } catch {
      // ignore
    }
    navigate('/login', { replace: true });
  };

  const displayName = user?.fullName
    || user?.full_name
    || user?.name
    || user?.email?.split('@')[0]
    || 'Tài khoản';
  const role = ROLE_LABELS[user?.role] || user?.role || 'Người dùng';
  const initials = getInitials(displayName) || 'U';
  const canViewConnect = !ROUTE_ROLES['/connect'] || ROUTE_ROLES['/connect'].includes(user?.role);
  const canViewTickets = !ROUTE_ROLES['/tickets'] || ROUTE_ROLES['/tickets'].includes(user?.role);

  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 50 }),
    enabled: Boolean(user && canViewConnect),
  });
  const storesList = Array.isArray(storesQuery.data)
    ? storesQuery.data
    : (storesQuery.data?.items ?? []);
  const hasConnectedStore = storesList.some(
    (s) => String(s?.status ?? '').toUpperCase() === 'CONNECTED',
  );

  const ticketsStatsQuery = useAppQuery({
    queryKey: ['tickets', 'stats'],
    queryFn: () => ticketService.getStats(),
    enabled: Boolean(user && canViewTickets),
  });
  const openTicketsCount = Number(
    ticketsStatsQuery.data?.open
    ?? ticketsStatsQuery.data?.open_count
    ?? ticketsStatsQuery.data?.openCount
    ?? 0,
  );

  return (
    <aside className="sidebar-container">
      <div className="sidebar-brand">
        <div className="sidebar-brand-icon">
          <Sparkles size={15} />
        </div>
        <div className="sidebar-brand-copy">
          <span className="sidebar-brand-title">HIGEN-ABSA</span>
          <span className="sidebar-brand-subtitle">TMĐT Analytics</span>
        </div>
      </div>

      <nav className="sidebar-nav" aria-label="Điều hướng chính">
        {NAV_GROUPS.map((group, groupIdx) => {
          const visibleItems = group.items.filter((item) => {
            const allowed = item.roles || ROUTE_ROLES[item.to];
            return !allowed || allowed.includes(user?.role);
          });
          if (visibleItems.length === 0) return null;
          return (
            <div key={group.label} className="sidebar-nav-group">
              <span
                className="sidebar-menu-label"
                style={groupIdx > 0 ? { marginTop: '12px' } : undefined}
              >
                {group.label}
              </span>
              {visibleItems.map((item) => {
                const Icon = item.icon;
                return (
                  <NavLink
                    key={item.to}
                    to={item.to}
                    className={({ isActive }) => `sidebar-nav-item ${isActive ? 'active' : ''}`}
                    title={item.label}
                  >
                    <Icon size={16} strokeWidth={1.7} />
                    <span className="sidebar-nav-label">{item.label}</span>
                    {item.showOpenTicketsBadge && openTicketsCount > 0 && (
                      <span
                        className="sidebar-badge danger"
                        aria-label={`${openTicketsCount} ticket đang mở`}
                        title={`${openTicketsCount} ticket OPEN`}
                      >
                        {openTicketsCount > 99 ? '99+' : openTicketsCount}
                      </span>
                    )}
                    {item.showConnectionDot && hasConnectedStore && (
                      <span className="sidebar-status-dot" aria-label="Đã kết nối sàn" title="Có gian hàng đang kết nối" />
                    )}
                  </NavLink>
                );
              })}
            </div>
          );
        })}
      </nav>

      <div className="sidebar-footer">
        {user ? (
          <>
            <div className="sidebar-user-avatar" aria-hidden="true">{initials}</div>
            <div className="sidebar-user-copy">
              <strong>{displayName}</strong>
              <span>{role}</span>
            </div>
            <button
              onClick={handleLogout}
              className="sidebar-logout-button"
              type="button"
              aria-label="Đăng xuất"
              title="Đăng xuất"
            >
              <LogOut size={15} strokeWidth={1.7} />
            </button>
          </>
        ) : (
          <Link
            to="/login"
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              width: '100%',
              padding: '8px 12px',
              background: '#4f46e5',
              color: '#ffffff',
              borderRadius: '6px',
              fontSize: '13px',
              fontWeight: 600,
              textDecoration: 'none',
            }}
          >
            Đăng nhập
          </Link>
        )}
      </div>
    </aside>
  );
}
