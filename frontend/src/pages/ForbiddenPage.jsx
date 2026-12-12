import React from 'react';
import { ShieldOff, ArrowLeft } from 'lucide-react';
import { useNavigate } from 'react-router-dom';

export default function ForbiddenPage() {
  const navigate = useNavigate();

  return (
    <div
      role="alert"
      data-testid="forbidden-page"
      style={{
        minHeight: '70vh',
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        padding: '32px 16px',
        textAlign: 'center',
      }}
    >
      <div
        style={{
          width: 68,
          height: 68,
          borderRadius: '50%',
          background: '#fef2f2',
          color: '#dc2626',
          display: 'grid',
          placeItems: 'center',
          marginBottom: 18,
          border: '1px solid #fecaca',
        }}
      >
        <ShieldOff size={32} />
      </div>

      <span
        style={{
          display: 'inline-block',
          padding: '4px 12px',
          borderRadius: 999,
          background: '#fee2e2',
          color: '#b91c1c',
          fontSize: 12,
          fontWeight: 700,
          letterSpacing: '0.04em',
          marginBottom: 10,
        }}
      >
        403 FORBIDDEN
      </span>

      <h1 style={{ fontSize: 24, fontWeight: 700, color: '#0f172a', margin: '0 0 8px' }}>
        Bạn không có quyền truy cập chức năng này
      </h1>

      <p style={{ fontSize: 14, color: '#64748b', maxWidth: 460, lineHeight: 1.6, margin: '0 0 24px' }}>
        Tài khoản hiện tại không đủ phân quyền (RBAC) để mở trang quản trị này. Vui lòng liên hệ Quản trị viên hệ thống nếu bạn cần cấp quyền.
      </p>

      <button
        type="button"
        onClick={() => navigate('/overview', { replace: true })}
        style={{
          display: 'inline-flex',
          alignItems: 'center',
          gap: 8,
          padding: '10px 20px',
          borderRadius: 8,
          background: '#4f46e5',
          color: '#fff',
          border: 'none',
          fontSize: 13.5,
          fontWeight: 600,
          cursor: 'pointer',
        }}
      >
        <ArrowLeft size={16} />
        Quay về Tổng quan
      </button>
    </div>
  );
}

