import { useState, useMemo } from 'react';
import {
  Users, Store, Search, ShieldAlert, Crown, X, Eye, BarChart3, Database, AlertCircle
} from 'lucide-react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import customerService from '../services/customerService';
import storeService from '../services/storeService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import PlatformStoreFilter, { PlatformBadge, normalizePlatformStore } from '../components/common/PlatformStoreFilter';
import './CustomersPage.css';

const RISK_BADGE = {
  NORMAL: 'badge--muted',
  LOW: 'badge--muted',
  MEDIUM: 'badge--neu',
  HIGH: 'badge--neg',
  POTENTIAL_BOMMER: 'badge--neg',
  VIP: 'badge--pos',
};

function normalizeCustomer(c) {
  return {
    id: c.id,
    storeId: c.storeId ?? c.store_id ?? null,
    storeName: c.storeName ?? c.store_name ?? 'Gian hàng',
    platformUserId: c.platformUserId ?? c.platform_user_id ?? '',
    displayName: c.displayName ?? c.display_name ?? 'Khách hàng ẩn danh',
    avatarUrl: c.avatarUrl ?? c.avatar_url ?? null,
    totalReviewsCount: c.totalReviewsCount ?? c.total_reviews_count ?? 0,
    riskLevel: c.riskLevel ?? c.risk_level ?? 'NORMAL',
    createdAt: c.createdAt ?? c.created_at ?? null,
    averageRating: Number(c.averageRating ?? c.average_rating ?? 0),
    posCount: c.posCount ?? c.pos_count ?? 0,
    neuCount: c.neuCount ?? c.neu_count ?? 0,
    negCount: c.negCount ?? c.neg_count ?? 0,
  };
}

export default function CustomersPage() {
  const navigate = useNavigate();
  const queryClient = useAppQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();

  const [selectedPlatform, setSelectedPlatform] = useState('ALL');
  const [selectedStoreId, setSelectedStoreId] = useState(() => searchParams.get('store') || '');
  const [seeding, setSeeding] = useState(false);
  const [actionError, setActionError] = useState('');

  const [search, setSearch] = useState(() => searchParams.get('search') || '');
  const [riskFilter, setRiskFilter] = useState(() => searchParams.get('risk') || '');
  const [page, setPage] = useState(() => Math.max(1, parseInt(searchParams.get('page') || '1', 10) || 1));
  const [pageSize] = useState(20);
  const [selectedCustomer, setSelectedCustomer] = useState(null);

  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 100 }),
  });

  const customersQuery = useAppQuery({
    queryKey: ['customers', { page, pageSize, riskFilter, search: search.trim(), selectedPlatform, selectedStoreId }],
    queryFn: () => customerService.getCustomers({
      page,
      pageSize,
      riskLevel: riskFilter || undefined,
      search: search.trim() || undefined,
      storeId: selectedStoreId || undefined,
      platformCode: !selectedStoreId && selectedPlatform !== 'ALL' ? selectedPlatform : undefined,
    }),
  });

  const stores = useMemo(
    () => (storesQuery.data?.items || []).map(normalizePlatformStore),
    [storesQuery.data]
  );

  const customers = useMemo(
    () => (customersQuery.data?.items || []).map(normalizeCustomer),
    [customersQuery.data]
  );
  const totalCount = customersQuery.data?.totalCount ?? customersQuery.data?.total_count ?? customers.length;
  const loading = customersQuery.isLoading;
  const error = actionError || customersQuery.error?.message || '';

  async function loadCustomers() {
    setActionError('');
    await queryClient.invalidateQueries({ queryKey: ['customers'] });
  }

  function updateQueryParams(nextValues) {
    setSearchParams((prev) => {
      const next = new URLSearchParams(prev);
      Object.entries(nextValues).forEach(([k, v]) => {
        if (v) next.set(k, String(v));
        else next.delete(k);
      });
      return next;
    }, { replace: true });
  }

  async function handleSeedSampleCatalog() {
    try {
      setSeeding(true);
      setActionError('');
      await storeService.seedSampleCatalog({ productCount: 5, reviewsPerProduct: 20, publishEvents: true });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['stores'] }),
        queryClient.invalidateQueries({ queryKey: ['customers'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
    } catch (err) {
      setActionError('Khởi tạo dữ liệu mẫu thất bại: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setSeeding(false);
    }
  }

  async function handleRiskChange(id, newRisk, e) {
    if (e) e.stopPropagation();
    try {
      setActionError('');
      const updated = await customerService.updateRiskLevel(id, newRisk);
      const normalizedRisk = updated?.riskLevel ?? updated?.risk_level ?? newRisk;
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['customers'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
      if (selectedCustomer?.id === id) {
        setSelectedCustomer((prev) => (prev ? { ...prev, riskLevel: normalizedRisk } : null));
      }
    } catch (err) {
      setActionError('Lỗi cập nhật mức rủi ro: ' + (err?.message || 'Dữ liệu không hợp lệ'));
    }
  }

  async function handleOpenDrawer(cust) {
    setSelectedCustomer(cust);
    try {
      const detail = await customerService.getCustomerById(cust.id);
      if (detail) {
        setSelectedCustomer(normalizeCustomer(detail));
      }
    } catch {
      // keep row item if detail lookup fails
    }
  }

  const vipCount = customers.filter((c) => c.riskLevel === 'VIP').length;
  const riskCount = customers.filter((c) => c.riskLevel === 'POTENTIAL_BOMMER' || c.riskLevel === 'HIGH').length;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div className="customers-page">
      <div className="customers-page__header">
        <div>
          <h1 className="customers-page__title">
            <Users size={22} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8 }} />
            Quản lý Khách hàng & Phân tích Rủi ro
          </h1>
          <p className="customers-page__subtitle">
            Phát hiện review bomber, phân loại khách VIP và tra cứu lịch sử đánh giá trực tiếp từ SQL Server
          </p>
        </div>

        <div className="customers-page__filters">
          <select
            className="input"
            aria-label="Lọc mức rủi ro"
            style={{ width: 'auto', minWidth: 180 }}
            value={riskFilter}
            onChange={(e) => {
              const val = e.target.value;
              setRiskFilter(val);
              setPage(1);
              updateQueryParams({ risk: val, page: 1 });
            }}
          >
            <option value="">Tất cả mức rủi ro</option>
            <option value="NORMAL">🟢 Bình thường (NORMAL)</option>
            <option value="VIP">⭐ Khách hàng VIP</option>
            <option value="POTENTIAL_BOMMER">🔴 Nghi ngờ BOMMER</option>
            <option value="HIGH">🟠 Rủi ro cao (HIGH)</option>
          </select>

          <div className="customers-search">
            <Search size={14} className="customers-search__icon" />
            <input
              type="text"
              className="customers-search__input"
              placeholder="Tìm tên khách hàng, mã sàn..."
              value={search}
              onChange={(e) => {
                const val = e.target.value;
                setSearch(val);
                setPage(1);
                updateQueryParams({ search: val, page: 1 });
              }}
            />
          </div>
        </div>
      </div>

      <PlatformStoreFilter
        stores={stores}
        selectedPlatform={selectedPlatform}
        selectedStoreId={selectedStoreId}
        onPlatformChange={(p) => {
          setSelectedPlatform(p);
          setPage(1);
        }}
        onStoreChange={(val) => {
          setSelectedStoreId(val);
          setPage(1);
          updateQueryParams({ store: val, page: 1 });
        }}
        label="Lọc khách hàng theo Sàn TMĐT và Gian hàng"
      />

      {error && (
        <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 14px', marginBottom: 16, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {error}
          </span>
          <button type="button" onClick={loadCustomers} style={{ padding: '5px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}>
            Thử lại
          </button>
        </div>
      )}

      {/* Stats Bar */}
      <div className="customers-stats stagger-children">
        <div className="customer-stat-card">
          <div className="customer-stat__icon customer-stat__icon--total"><Users size={20} /></div>
          <div>
            <div className="customer-stat__value">{totalCount.toLocaleString('vi-VN')}</div>
            <div className="customer-stat__label">Tổng khách hàng theo dõi</div>
          </div>
        </div>
        <div className="customer-stat-card">
          <div className="customer-stat__icon customer-stat__icon--vip"><Crown size={20} /></div>
          <div>
            <div className="customer-stat__value">{vipCount}</div>
            <div className="customer-stat__label">Khách hàng VIP (trang hiện tại)</div>
          </div>
        </div>
        <div className="customer-stat-card">
          <div className="customer-stat__icon customer-stat__icon--risk"><ShieldAlert size={20} /></div>
          <div>
            <div className="customer-stat__value">{riskCount}</div>
            <div className="customer-stat__label">Nghi ngờ Rủi ro / Bomber</div>
          </div>
        </div>
      </div>

      {/* Table or Empty State */}
      <div className="customers-table-wrapper">
        {loading ? (
          <div className="empty-state">Đang tải danh sách khách hàng...</div>
        ) : customers.length === 0 ? (
          <div className="empty-state" data-testid="customers-empty-state" style={{ padding: '44px 20px' }}>
            <Users size={38} style={{ color: '#94a3b8', marginBottom: 10 }} />
            <h3 style={{ margin: '0 0 8px', fontSize: 16, color: '#0f172a' }}>Chưa có dữ liệu khách hàng</h3>
            <p style={{ margin: '0 auto 18px', maxWidth: 440, fontSize: 13, color: '#64748b' }}>
              Đồng bộ đánh giá từ gian hàng hoặc khởi tạo dữ liệu mẫu vào SQL Server để xây dựng hồ sơ khách hàng.
            </p>
            <div style={{ display: 'inline-flex', gap: 10 }}>
              <button
                type="button"
                className="btn btn--primary"
                disabled={seeding}
                onClick={handleSeedSampleCatalog}
              >
                <Database size={14} /> {seeding ? 'Đang tạo dữ liệu mẫu...' : 'Khởi tạo dữ liệu mẫu'}
              </button>
              <button type="button" className="btn btn--secondary" onClick={() => navigate('/connect')}>
                <Store size={14} /> Kết nối Gian hàng
              </button>
            </div>
          </div>
        ) : (
          <>
            <table className="customers-table">
              <thead>
                <tr>
                  <th>Khách hàng</th>
                  <th>Mã trên sàn</th>
                  <th>Gian hàng</th>
                  <th>Số lượt đánh giá</th>
                  <th>Phân loại Rủi ro / VIP</th>
                  <th style={{ textAlign: 'right' }}>Phân tích</th>
                </tr>
              </thead>
              <tbody>
                {customers.map((c) => (
                  <tr key={c.id} onClick={() => handleOpenDrawer(c)} style={{ cursor: 'pointer' }}>
                    <td style={{ fontWeight: 600, color: 'var(--surface-900)' }}>{c.displayName}</td>
                    <td style={{ fontFamily: 'monospace', fontSize: 12, color: 'var(--surface-500)' }}>{c.platformUserId}</td>
                    <td>
                      <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                        <PlatformBadge
                          code={stores.find((s) => (c.storeId && s.id === c.storeId) || s.storeName === c.storeName)?.platformCode}
                        />
                        <span>{c.storeName}</span>
                      </span>
                    </td>
                    <td><strong>{c.totalReviewsCount}</strong> đánh giá</td>
                    <td onClick={(e) => e.stopPropagation()}>
                      <select
                        className="customer-risk-select"
                        aria-label={`Mức rủi ro của ${c.displayName}`}
                        value={c.riskLevel}
                        onChange={(e) => handleRiskChange(c.id, e.target.value, e)}
                      >
                        <option value="NORMAL">NORMAL (Bình thường)</option>
                        <option value="VIP">VIP (Thân thiết)</option>
                        <option value="POTENTIAL_BOMMER">POTENTIAL_BOMMER (Nghi ngờ)</option>
                        <option value="HIGH">HIGH (Rủi ro cao)</option>
                        <option value="MEDIUM">MEDIUM (Trung bình)</option>
                        <option value="LOW">LOW (Thấp)</option>
                      </select>
                    </td>
                    <td style={{ textAlign: 'right' }} onClick={(e) => e.stopPropagation()}>
                      <button
                        type="button"
                        className="btn btn--secondary btn--sm"
                        onClick={() => navigate(`/customers/${c.id}/analysis`, { state: { customer: c } })}
                      >
                        <Eye size={13} /> Chi tiết
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            {totalPages > 1 && (
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '12px 16px', borderTop: '1px solid var(--surface-200)', fontSize: 12.5 }}>
                <span>Trang {page} / {totalPages} ({totalCount} khách hàng)</span>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="button"
                    className="btn btn--secondary btn--sm"
                    disabled={page <= 1}
                    onClick={() => { setPage((p) => p - 1); updateQueryParams({ page: page - 1 }); }}
                  >
                    Trước
                  </button>
                  <button
                    type="button"
                    className="btn btn--secondary btn--sm"
                    disabled={page >= totalPages}
                    onClick={() => { setPage((p) => p + 1); updateQueryParams({ page: page + 1 }); }}
                  >
                    Sau
                  </button>
                </div>
              </div>
            )}
          </>
        )}
      </div>

      {/* Customer Detail Modal */}
      {selectedCustomer && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setSelectedCustomer(null)}>
          <div className="modal-content animate-scale-in" style={{ maxWidth: 480 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700 }}>{selectedCustomer.displayName}</h3>
              <button type="button" onClick={() => setSelectedCustomer(null)} style={{ background: 'none', border: 'none', cursor: 'pointer' }}>
                <X size={18} />
              </button>
            </div>
            <div style={{ fontSize: 13, color: '#475569', marginBottom: 14 }}>
              Mã người dùng: <code>{selectedCustomer.platformUserId}</code> · Gian hàng: <strong>{selectedCustomer.storeName}</strong>
            </div>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 10, marginBottom: 16 }}>
              <div style={{ padding: 10, borderRadius: 8, background: '#dcfce7', textAlign: 'center' }}>
                <div style={{ fontSize: 18, fontWeight: 700, color: '#166534' }}>{selectedCustomer.posCount}</div>
                <div style={{ fontSize: 11, color: '#166534' }}>Tích cực</div>
              </div>
              <div style={{ padding: 10, borderRadius: 8, background: '#fef9c3', textAlign: 'center' }}>
                <div style={{ fontSize: 18, fontWeight: 700, color: '#854d0e' }}>{selectedCustomer.neuCount}</div>
                <div style={{ fontSize: 11, color: '#854d0e' }}>Trung tính</div>
              </div>
              <div style={{ padding: 10, borderRadius: 8, background: '#fee2e2', textAlign: 'center' }}>
                <div style={{ fontSize: 18, fontWeight: 700, color: '#b91c1c' }}>{selectedCustomer.negCount}</div>
                <div style={{ fontSize: 11, color: '#b91c1c' }}>Tiêu cực</div>
              </div>
            </div>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <span className={`badge ${RISK_BADGE[selectedCustomer.riskLevel] || 'badge--muted'}`}>
                {selectedCustomer.riskLevel}
              </span>
              <button
                type="button"
                className="btn btn--primary btn--sm"
                onClick={() => navigate(`/customers/${selectedCustomer.id}/analysis`, { state: { customer: selectedCustomer } })}
              >
                <BarChart3 size={14} /> Mở trang phân tích đầy đủ
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
