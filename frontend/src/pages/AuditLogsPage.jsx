import { useState } from 'react';
import { ShieldCheck, Search, RefreshCw, Eye, X, AlertCircle, ChevronLeft, ChevronRight } from 'lucide-react';
import auditLogService from '../services/auditLogService';
import { useAppQuery } from '../lib/queryClient';
import './UsersPage.css';

const ACTION_BADGES = {
  ADDED: 'badge--pos',
  MODIFIED: 'badge--neu',
  DELETED: 'badge--neg',
  LOGIN: 'badge--muted',
  REGISTER: 'badge--pos',
};

function parseJsonObject(raw) {
  if (!raw) return null;
  if (typeof raw === 'object') return raw;
  try {
    return JSON.parse(raw);
  } catch {
    return { _raw: String(raw) };
  }
}

export default function AuditLogsPage() {
  const [page, setPage] = useState(1);
  const pageSize = 20;
  const [filters, setFilters] = useState({
    action: '',
    entityName: '',
    userId: '',
    dateFrom: '',
    dateTo: '',
  });
  const [selectedLog, setSelectedLog] = useState(null);

  const { data, isLoading, error, refetch } = useAppQuery({
    queryKey: ['audit-logs', { page, pageSize, ...filters }],
    queryFn: () => auditLogService.getAuditLogs({
      page,
      pageSize,
      action: filters.action || undefined,
      entityName: filters.entityName || undefined,
      userId: filters.userId.trim() || undefined,
      dateFrom: filters.dateFrom || undefined,
      dateTo: filters.dateTo || undefined,
    }),
  });

  const logs = Array.isArray(data?.items) ? data.items : [];
  const totalCount = data?.totalCount ?? data?.total_count ?? logs.length;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  const oldObj = selectedLog ? parseJsonObject(selectedLog.oldValuesJson ?? selectedLog.old_values_json) : null;
  const newObj = selectedLog ? parseJsonObject(selectedLog.newValuesJson ?? selectedLog.new_values_json) : null;
  const diffKeys = selectedLog
    ? Array.from(new Set([...(oldObj ? Object.keys(oldObj) : []), ...(newObj ? Object.keys(newObj) : [])]))
    : [];

  return (
    <div className="users-page fadeInUp">
      <div className="users-header">
        <div>
          <h1 className="users-title" style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            <ShieldCheck size={22} color="#4f46e5" />
            Nhật ký Kiểm toán Hệ thống (Audit Logs)
          </h1>
          <p className="users-subtitle">
            Theo dõi tự động toàn bộ thay đổi cấu hình, tài khoản, kết nối sàn và ticket (đã che trường nhạy cảm)
          </p>
        </div>
        <button type="button" className="btn btn--secondary btn--sm" onClick={() => refetch()}>
          <RefreshCw size={14} /> Làm mới
        </button>
      </div>

      {/* Filters */}
      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(160px, 1fr))',
          gap: 10,
          marginBottom: 16,
          background: '#fff',
          padding: 14,
          borderRadius: 10,
          border: '1px solid #e2e8f0',
        }}
      >
        <div>
          <label style={{ display: 'block', fontSize: 11, fontWeight: 600, color: '#64748b', marginBottom: 4 }}>Hành động</label>
          <select
            className="input"
            value={filters.action}
            onChange={(e) => { setPage(1); setFilters((p) => ({ ...p, action: e.target.value })); }}
          >
            <option value="">Tất cả hành động</option>
            <option value="ADDED">ADDED (Thêm mới)</option>
            <option value="MODIFIED">MODIFIED (Chỉnh sửa)</option>
            <option value="DELETED">DELETED (Xóa)</option>
            <option value="LOGIN">LOGIN (Đăng nhập)</option>
            <option value="REGISTER">REGISTER (Đăng ký)</option>
          </select>
        </div>

        <div>
          <label style={{ display: 'block', fontSize: 11, fontWeight: 600, color: '#64748b', marginBottom: 4 }}>Đối tượng (Entity)</label>
          <select
            className="input"
            value={filters.entityName}
            onChange={(e) => { setPage(1); setFilters((p) => ({ ...p, entityName: e.target.value })); }}
          >
            <option value="">Tất cả đối tượng</option>
            <option value="SystemUser">SystemUser</option>
            <option value="Tenant">Tenant</option>
            <option value="StoreConnection">StoreConnection</option>
            <option value="ResponseTemplate">ResponseTemplate</option>
            <option value="AutomationRule">AutomationRule</option>
            <option value="Ticket">Ticket</option>
          </select>
        </div>

        <div>
          <label style={{ display: 'block', fontSize: 11, fontWeight: 600, color: '#64748b', marginBottom: 4 }}>User ID (UUID)</label>
          <div style={{ position: 'relative' }}>
            <input
              type="text"
              className="input"
              placeholder="Lọc theo UserId..."
              value={filters.userId}
              onChange={(e) => { setPage(1); setFilters((p) => ({ ...p, userId: e.target.value })); }}
            />
          </div>
        </div>

        <div>
          <label style={{ display: 'block', fontSize: 11, fontWeight: 600, color: '#64748b', marginBottom: 4 }}>Từ ngày</label>
          <input
            type="date"
            className="input"
            value={filters.dateFrom}
            onChange={(e) => { setPage(1); setFilters((p) => ({ ...p, dateFrom: e.target.value })); }}
          />
        </div>

        <div>
          <label style={{ display: 'block', fontSize: 11, fontWeight: 600, color: '#64748b', marginBottom: 4 }}>Đến ngày</label>
          <input
            type="date"
            className="input"
            value={filters.dateTo}
            onChange={(e) => { setPage(1); setFilters((p) => ({ ...p, dateTo: e.target.value })); }}
          />
        </div>
      </div>

      {error && (
        <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 14px', marginBottom: 16, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {error?.message || 'Không thể tải Nhật ký kiểm toán.'}
          </span>
          <button type="button" onClick={() => refetch()} className="btn btn--secondary btn--sm">Thử lại</button>
        </div>
      )}

      <div className="users-table-card">
        <table className="users-table">
          <thead>
            <tr>
              <th>Thời gian</th>
              <th>Người thực hiện</th>
              <th>Hành động</th>
              <th>Đối tượng</th>
              <th>Địa chỉ IP</th>
              <th style={{ textAlign: 'right' }}>Chi tiết Diff</th>
            </tr>
          </thead>
          <tbody>
            {isLoading ? (
              <tr><td colSpan={6} style={{ textAlign: 'center', padding: 24, color: '#64748b' }}>Đang tải nhật ký kiểm toán...</td></tr>
            ) : logs.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: 32, color: '#64748b' }}>
                  <Search size={24} style={{ marginBottom: 8, opacity: 0.4 }} />
                  <div>Chưa có bản ghi kiểm toán khớp bộ lọc.</div>
                </td>
              </tr>
            ) : (
              logs.map((log) => {
                const action = String(log.action || '').toUpperCase();
                const createdAt = log.createdAt ?? log.created_at;
                const userName = log.userName ?? log.user_name ?? 'Hệ thống / Worker';
                const entityName = log.entityName ?? log.entity_name ?? '';
                const entityId = log.entityId ?? log.entity_id ?? '';
                const ipAddress = log.ipAddress ?? log.ip_address ?? '-';
                return (
                  <tr key={log.id}>
                    <td style={{ fontSize: 12.5, whiteSpace: 'nowrap' }}>
                      {createdAt ? new Date(createdAt).toLocaleString('vi-VN') : '-'}
                    </td>
                    <td>
                      <div style={{ fontWeight: 600, fontSize: 13 }}>{userName}</div>
                      {(log.userId ?? log.user_id) && (
                        <div style={{ fontSize: 11, color: '#94a3b8' }}>{log.userId ?? log.user_id}</div>
                      )}
                    </td>
                    <td>
                      <span className={`badge ${ACTION_BADGES[action] || 'badge--muted'}`}>{action}</span>
                    </td>
                    <td>
                      <div style={{ fontWeight: 600, fontSize: 13 }}>{entityName}</div>
                      {entityId && <div style={{ fontSize: 11, color: '#64748b' }}>{entityId}</div>}
                    </td>
                    <td style={{ fontSize: 12.5, color: '#475569' }}>{ipAddress}</td>
                    <td style={{ textAlign: 'right' }}>
                      <button
                        type="button"
                        className="btn btn--secondary btn--sm"
                        onClick={() => setSelectedLog(log)}
                      >
                        <Eye size={13} /> Xem Diff
                      </button>
                    </td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      {totalPages > 1 && (
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: 14, fontSize: 13, color: '#64748b' }}>
          <span>Trang {page}/{totalPages} · {totalCount} bản ghi</span>
          <div style={{ display: 'flex', gap: 6 }}>
            <button type="button" className="btn btn--secondary btn--sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
              <ChevronLeft size={14} /> Trước
            </button>
            <button type="button" className="btn btn--secondary btn--sm" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
              Sau <ChevronRight size={14} />
            </button>
          </div>
        </div>
      )}

      {/* JSON Diff Modal */}
      {selectedLog && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setSelectedLog(null)}>
          <div className="modal-content animate-scale-in" style={{ maxWidth: 760 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
              <h3 style={{ margin: 0, fontSize: 16, fontWeight: 700 }}>
                Chi tiết Thay đổi — {selectedLog.entityName ?? selectedLog.entity_name} ({selectedLog.action})
              </h3>
              <button type="button" onClick={() => setSelectedLog(null)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#64748b' }}>
                <X size={18} />
              </button>
            </div>

            {selectedLog.details && (
              <div style={{ background: '#f8fafc', padding: 10, borderRadius: 8, marginBottom: 14, fontSize: 13 }}>
                <strong>Ghi chú:</strong> {selectedLog.details}
              </div>
            )}

            {diffKeys.length > 0 ? (
              <div style={{ maxHeight: 400, overflowY: 'auto', border: '1px solid #e2e8f0', borderRadius: 8 }}>
                <table className="users-table">
                  <thead>
                    <tr>
                      <th>Thuộc tính</th>
                      <th>Giá trị cũ (Old)</th>
                      <th>Giá trị mới (New)</th>
                    </tr>
                  </thead>
                  <tbody>
                    {diffKeys.map((k) => {
                      const oVal = oldObj ? oldObj[k] : undefined;
                      const nVal = newObj ? newObj[k] : undefined;
                      const changed = JSON.stringify(oVal) !== JSON.stringify(nVal);
                      return (
                        <tr key={k} style={{ background: changed ? '#fefce8' : 'transparent' }}>
                          <td style={{ fontWeight: 600, fontSize: 12.5 }}>{k}</td>
                          <td style={{ fontSize: 12, color: '#991b1b', wordBreak: 'break-all' }}>
                            {oVal === undefined ? '—' : typeof oVal === 'object' ? JSON.stringify(oVal) : String(oVal)}
                          </td>
                          <td style={{ fontSize: 12, color: '#166534', wordBreak: 'break-all' }}>
                            {nVal === undefined ? '—' : typeof nVal === 'object' ? JSON.stringify(nVal) : String(nVal)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            ) : (
              <p style={{ fontSize: 13, color: '#64748b' }}>Bản ghi này không có payload JSON trước/sau.</p>
            )}

            <div style={{ display: 'flex', justifyContent: 'flex-end', marginTop: 16 }}>
              <button type="button" className="btn btn--secondary" onClick={() => setSelectedLog(null)}>Đóng</button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
