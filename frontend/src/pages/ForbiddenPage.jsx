import { Link } from 'react-router-dom';
import { ShieldOff } from 'lucide-react';

export default function ForbiddenPage() {
  return (
    <div role="alert" style={{ textAlign: 'center', padding: '80px 24px' }}>
      <ShieldOff size={48} />
      <h1 style={{ fontSize: 28, fontWeight: 800, marginTop: 16 }}>403 – Không có quyền truy cập</h1>
      <p style={{ color: '#64748b', margin: '8px 0 24px' }}>
        Tài khoản của bạn không đủ quyền để xem trang này.
      </p>
      <Link to="/overview" style={{ color: '#0B57D0', fontWeight: 700 }}>Về trang tổng quan</Link>
    </div>
  );
}
