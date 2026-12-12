import { useState, useMemo } from 'react';
import { Building2, Plus, RefreshCw, X, AlertCircle, Pencil, CheckCircle2, XCircle } from 'lucide-react';
import tenantService from '../services/tenantService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import './UsersPage.css';

const PLAN_TIERS = ['FREE', 'PRO', 'ENTERPRISE'];

function mapTenantDto(t) {
  return {
    id: t.id,
    name: t.name ?? '',
    planTier: t.planTier ?? t.plan_tier ?? 'FREE',
    isActive: t.isActive ?? t.is_active ?? true,
    quotaPerMonth: t.quotaPerMonth ?? t.quota_per_month ?? 5000,
    usedQuotaThisMonth: t.usedQuotaThisMonth ?? t.used_quota_this_month ?? 0,
    createdAt: t.createdAt ?? t.created_at ?? null,
  };
}

export default function TenantsPage() {
  const queryClient = useAppQueryClient();
  const [mutationError, setMutationError] = useState('');

  const [showModal, setShowModal] = useState(false);
  const [editingTenant, setEditingTenant] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [formData, setFormData] = useState({
    name: '',
    planTier: 'PRO',
    quotaPerMonth: 10000,
    isActive: true,
  });

  const tenantsQuery = useAppQuery({
    queryKey: ['tenants'],
    queryFn: () => tenantService.getTenants(),
  });

  const tenants = useMemo(() => {
    const res = tenantsQuery.data;
    const raw = Array.isArray(res) ? res : (res?.items || []);
    return raw.map(mapTenantDto);
  }, [tenantsQuery.data]);

  const loading = tenantsQuery.isLoading;
  const errorMessage = mutationError
    || (tenantsQuery.error ? ('Không thể tải danh sách Tenant: ' + (tenantsQuery.error?.message || 'Lỗi máy chủ')) : '');

  function setErrorMessage(msg) {
    setMutationError(msg || '');
  }

  async function loadTenants() {
    setMutationError('');
    await queryClient.invalidateQueries({ queryKey: ['tenants'] });
  }

  function openCreateModal() {
    setEditingTenant(null);
    setFormData({ name: '', planTier: 'PRO', quotaPerMonth: 10000, isActive: true });
    setShowModal(true);
  }

  function openEditModal(tenant) {
    setEditingTenant(tenant);
    setFormData({
      name: tenant.name,
      planTier: tenant.planTier || 'FREE',
      quotaPerMonth: tenant.quotaPerMonth ?? 5000,
      isActive: Boolean(tenant.isActive),
    });
    setShowModal(true);
  }

  async function handleSubmit(e) {
    e.preventDefault();
    setErrorMessage('');
    try {
      setSubmitting(true);
      if (editingTenant) {
        await tenantService.updateTenant(editingTenant.id, {
          name: formData.name.trim(),
          plan_tier: formData.planTier,
          quota_per_month: parseInt(formData.quotaPerMonth, 10) || 5000,
          is_active: Boolean(formData.isActive),
        });
      } else {
        await tenantService.createTenant({
          name: formData.name.trim(),
          plan_tier: formData.planTier,
          quota_per_month: parseInt(formData.quotaPerMonth, 10) || 5000,
        });
      }
      await queryClient.invalidateQueries({ queryKey: ['tenants'] });
      setShowModal(false);
      setEditingTenant(null);
    } catch (err) {
      setErrorMessage(err?.message || 'Không thể lưu Tenant');
    } finally {
      setSubmitting(false);
    }
  }

  async function handleToggleActive(tenant) {
    setErrorMessage('');
    try {
      await tenantService.updateTenant(tenant.id, {
        is_active: !tenant.isActive,
      });
      await queryClient.invalidateQueries({ queryKey: ['tenants'] });
    } catch (err) {
      setErrorMessage('Không thể đổi trạng thái Tenant: ' + (err?.message || 'Lỗi máy chủ'));
    }
  }

  const activeCount = tenants.filter((t) => t.isActive).length;
  const totalUsedQuota = tenants.reduce((sum, t) => sum + (t.usedQuotaThisMonth || 0), 0);

  return (
    <div className="users-page fadeInUp">
      <div className="users-header">
        <div>
          <h1 className="users-title">
            <Building2 className="text-accent" size={28} />
            Quản lý Tenant Nền Tảng
            <span className="users-title-badge">SUPER_ADMIN</span>
          </h1>
          <p className="users-subtitle">
            Cấp phát Tenant mới, cấu hình gói cước (Plan Tier), hạn mức AI hàng tháng và kiểm soát trạng thái hoạt động
          </p>
        </div>

        <div className="users-actions">
          <button className="btn btn-secondary" onClick={loadTenants} disabled={loading}>
            <RefreshCw size={16} className={loading ? 'spin' : ''} />
            Làm mới
          </button>
          <button className="btn btn-primary" onClick={openCreateModal}>
            <Plus size={18} />
            Tạo Tenant Mới
          </button>
        </div>
      </div>

      {errorMessage && (
        <div role="alert" style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '10px 14px', marginBottom: 16, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {errorMessage}
          </span>
          <button type="button" onClick={() => setErrorMessage('')} style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#b91c1c' }}>
            <X size={14} />
          </button>
        </div>
      )}

      <div className="users-stats-grid">
        <div className="card user-stat-card total stagger-1">
          <div className="user-stat-icon"><Building2 size={24} /></div>
          <div>
            <div className="user-stat-value">{tenants.length}</div>
            <div className="user-stat-label">Tổng số Tenant</div>
          </div>
        </div>
        <div className="card user-stat-card manager stagger-2">
          <div className="user-stat-icon"><CheckCircle2 size={24} /></div>
          <div>
            <div className="user-stat-value">{activeCount}</div>
            <div className="user-stat-label">Đang hoạt động</div>
          </div>
        </div>
        <div className="card user-stat-card admin stagger-3">
          <div className="user-stat-icon"><XCircle size={24} /></div>
          <div>
            <div className="user-stat-value">{tenants.length - activeCount}</div>
            <div className="user-stat-label">Đang tạm khóa</div>
          </div>
        </div>
        <div className="card user-stat-card cskh stagger-4">
          <div className="user-stat-icon"><RefreshCw size={24} /></div>
          <div>
            <div className="user-stat-value">{totalUsedQuota.toLocaleString('vi-VN')}</div>
            <div className="user-stat-label">Quota AI đã dùng tháng này</div>
          </div>
        </div>
      </div>

      <div className="card" style={{ overflowX: 'auto' }}>
        <table className="users-table">
          <thead>
            <tr>
              <th>Tên Tenant</th>
              <th>Gói cước</th>
              <th>Quota AI tháng này</th>
              <th>Trạng thái</th>
              <th>Ngày tạo</th>
              <th style={{ textAlign: 'right' }}>Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {loading ? (
              <tr><td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>Đang tải danh sách Tenant...</td></tr>
            ) : tenants.length === 0 ? (
              <tr><td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>Chưa có Tenant nào.</td></tr>
            ) : (
              tenants.map((t) => {
                const pct = t.quotaPerMonth > 0 ? Math.min(100, Math.round((t.usedQuotaThisMonth / t.quotaPerMonth) * 100)) : 0;
                return (
                  <tr key={t.id}>
                    <td>
                      <div style={{ fontWeight: 700, color: 'var(--color-slate-900)' }}>{t.name}</div>
                      <div style={{ fontSize: 11, color: 'var(--color-slate-400)', fontFamily: 'monospace' }}>{t.id}</div>
                    </td>
                    <td>
                      <span className="role-badge ADMIN">{t.planTier}</span>
                    </td>
                    <td>
                      <div style={{ fontWeight: 600, fontSize: 13 }}>
                        {t.usedQuotaThisMonth.toLocaleString('vi-VN')} / {t.quotaPerMonth.toLocaleString('vi-VN')}
                      </div>
                      <div style={{ width: 120, height: 6, background: '#e2e8f0', borderRadius: 99, marginTop: 4, overflow: 'hidden' }}>
                        <div style={{ width: `${pct}%`, height: '100%', background: pct >= 90 ? '#ef4444' : '#4f46e5' }} />
                      </div>
                    </td>
                    <td>
                      <span className={`status-pill ${t.isActive ? 'active' : 'locked'}`}>
                        <span className="status-dot" />
                        {t.isActive ? 'Hoạt động' : 'Tạm khóa'}
                      </span>
                    </td>
                    <td style={{ fontSize: 12, color: 'var(--color-slate-500)' }}>
                      {t.createdAt ? new Date(t.createdAt).toLocaleDateString('vi-VN') : '---'}
                    </td>
                    <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        style={{ padding: '6px 10px', fontSize: 12, marginRight: 8 }}
                        onClick={() => openEditModal(t)}
                      >
                        <Pencil size={13} /> Sửa
                      </button>
                      <button
                        type="button"
                        className={`btn ${t.isActive ? 'btn-danger' : 'btn-secondary'}`}
                        style={{ padding: '6px 10px', fontSize: 12 }}
                        onClick={() => handleToggleActive(t)}
                      >
                        {t.isActive ? 'Khóa' : 'Mở khóa'}
                      </button>
                    </td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      {showModal && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setShowModal(false)}>
          <div className="modal-content scaleIn" style={{ maxWidth: 460 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16 }}>
              <h3 style={{ margin: 0 }}>{editingTenant ? 'Cập nhật Tenant' : 'Tạo Tenant Mới'}</h3>
              <button type="button" onClick={() => setShowModal(false)} style={{ background: 'none', border: 'none', cursor: 'pointer' }}>
                <X size={18} />
              </button>
            </div>
            <form onSubmit={handleSubmit}>
              <div style={{ marginBottom: 14 }}>
                <label className="label" style={{ marginBottom: 6 }}>Tên doanh nghiệp / Tenant</label>
                <input
                  className="input"
                  type="text"
                  required
                  value={formData.name}
                  onChange={(e) => setFormData({ ...formData, name: e.target.value })}
                  placeholder="Ví dụ: Công ty ABC Store"
                />
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12, marginBottom: 14 }}>
                <div>
                  <label className="label" style={{ marginBottom: 6 }}>Gói cước (Plan Tier)</label>
                  <select
                    className="input"
                    value={formData.planTier}
                    onChange={(e) => setFormData({ ...formData, planTier: e.target.value })}
                  >
                    {PLAN_TIERS.map((tier) => (
                      <option key={tier} value={tier}>{tier}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="label" style={{ marginBottom: 6 }}>Hạn mức AI / tháng</label>
                  <input
                    className="input"
                    type="number"
                    min="1"
                    required
                    value={formData.quotaPerMonth}
                    onChange={(e) => setFormData({ ...formData, quotaPerMonth: e.target.value })}
                  />
                </div>
              </div>
              {editingTenant && (
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, marginBottom: 16, fontSize: 13 }}>
                  <input
                    type="checkbox"
                    checked={formData.isActive}
                    onChange={(e) => setFormData({ ...formData, isActive: e.target.checked })}
                  />
                  Tenant đang hoạt động
                </label>
              )}
              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
                <button type="button" className="btn btn-secondary" onClick={() => setShowModal(false)} disabled={submitting}>Hủy</button>
                <button type="submit" className="btn btn-primary" disabled={submitting}>
                  {submitting ? 'Đang lưu...' : (editingTenant ? 'Lưu thay đổi' : 'Tạo Tenant')}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}

