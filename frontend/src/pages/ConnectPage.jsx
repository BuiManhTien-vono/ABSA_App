import { useState, useMemo } from 'react';
import {
  RefreshCw, Plus, Trash2, CheckCircle2, AlertTriangle, FileSpreadsheet,
  X, ChevronRight, Database, Store, AlertCircle
} from 'lucide-react';
import { useNavigate } from 'react-router-dom';
import storeService from '../services/storeService';
import ExcelUploadModal from '../components/ExcelUploadModal';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';

const PLATFORM_META = {
  SHOPEE: {
    code: 'SHOPEE',
    slug: 'shopee',
    name: 'Shopee Việt Nam',
    icon: '🛒',
    color: '#ee4d2d',
    gradient: 'linear-gradient(135deg, #ee4d2d, #ff6633)',
    description: 'Kết nối gian hàng Shopee Open Platform để đồng bộ và phân tích ABSA',
  },
  LAZADA: {
    code: 'LAZADA',
    slug: 'lazada',
    name: 'Lazada Việt Nam',
    icon: '🏪',
    color: '#0f146d',
    gradient: 'linear-gradient(135deg, #0f146d, #2b31a6)',
    description: 'Kết nối Lazada Open Platform để theo dõi cảm xúc theo khía cạnh',
  },
  TIKI: {
    code: 'TIKI',
    slug: 'tiki',
    name: 'Tiki Việt Nam',
    icon: '📘',
    color: '#0b74e5',
    gradient: 'linear-gradient(135deg, #0b74e5, #35a7ff)',
    description: 'Kết nối Tiki Open API để quản trị chất lượng sản phẩm và dịch vụ',
  },
  TIKTOK_SHOP: {
    code: 'TIKTOK_SHOP',
    slug: 'tiktok-shop',
    name: 'TikTok Shop Việt Nam',
    icon: '🎵',
    color: '#111827',
    gradient: 'linear-gradient(135deg, #111827, #374151)',
    description: 'Kết nối TikTok Shop Partner API để phân tích phản hồi sau Livestream',
  },
};

function normalizePlatform(p) {
  const code = String(p.code ?? p.platformCode ?? p.platform_code ?? '').toUpperCase();
  return {
    id: p.id,
    code,
    name: p.name ?? PLATFORM_META[code]?.name ?? code,
    isActive: p.isActive ?? p.is_active ?? true,
  };
}

function normalizeStore(s) {
  const platformCode = String(s.platformCode ?? s.platform_code ?? '').toUpperCase();
  return {
    id: s.id,
    platformId: s.platformId ?? s.platform_id,
    platformCode,
    platformName: s.platformName ?? s.platform_name ?? PLATFORM_META[platformCode]?.name ?? platformCode,
    storeName: s.storeName ?? s.store_name ?? '',
    storeCodeOnPlatform: s.storeCodeOnPlatform ?? s.store_code_on_platform ?? '',
    status: String(s.status ?? 'CONNECTED').toUpperCase(),
    productCount: s.productCount ?? s.product_count ?? 0,
    reviewCount: s.reviewCount ?? s.review_count ?? 0,
    lastSyncedAt: s.lastSyncedAt ?? s.last_synced_at ?? null,
  };
}

export default function ConnectPage() {
  const navigate = useNavigate();
  const queryClient = useAppQueryClient();
  const [seeding, setSeeding] = useState(false);
  const [syncingId, setSyncingId] = useState(null);

  const [showModal, setShowModal] = useState(false);
  const [showExcelModal, setShowExcelModal] = useState(false);
  const [formData, setFormData] = useState({
    platformId: '',
    storeName: '',
    storeCodeOnPlatform: '',
    accessToken: '',
  });
  const [seedSampleData, setSeedSampleData] = useState(false);
  const [formError, setFormError] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [toast, setToast] = useState(null);

  function showToast(message, type = 'success') {
    setToast({ message, type });
    window.setTimeout(() => setToast(null), 3500);
  }

  const platformsQuery = useAppQuery({
    queryKey: ['platforms'],
    queryFn: () => storeService.getPlatforms(),
  });
  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 100 }),
  });

  const platforms = useMemo(() => {
    const raw = platformsQuery.data;
    return (Array.isArray(raw) ? raw : (raw?.items || [])).map(normalizePlatform);
  }, [platformsQuery.data]);

  const stores = useMemo(() => {
    const raw = storesQuery.data;
    return (raw?.items || (Array.isArray(raw) ? raw : [])).map(normalizeStore);
  }, [storesQuery.data]);

  const loading = platformsQuery.isLoading || storesQuery.isLoading;
  const loadError = (platformsQuery.error || storesQuery.error)?.message
    ? ((platformsQuery.error || storesQuery.error).message || 'Không thể tải danh sách sàn và gian hàng từ máy chủ.')
    : '';

  async function loadData() {
    await queryClient.invalidateQueries({ queryKey: ['platforms'] });
    await queryClient.invalidateQueries({ queryKey: ['stores'] });
    queryClient.invalidateQueries({ queryKey: ['dashboard'] });
  }

  function openCreateModalForPlatform(platformCode = null) {
    setFormError('');
    let defaultPid = platforms[0]?.id ?? '';
    if (platformCode) {
      const matched = platforms.find((p) => p.code === platformCode);
      if (matched) defaultPid = matched.id;
    }
    setFormData({
      platformId: defaultPid,
      storeName: '',
      storeCodeOnPlatform: '',
      accessToken: '',
    });
    setShowModal(true);
  }

  async function handleSeedSampleCatalog() {
    try {
      setSeeding(true);
      const res = await storeService.seedSampleCatalog({
        productCount: 5,
        reviewsPerProduct: 20,
        publishEvents: true,
      });
      const prodCount = res?.products_created ?? res?.productsCreated ?? 5;
      const revCount = res?.reviews_created ?? res?.reviewsCreated ?? 100;
      showToast(`Đã khởi tạo ${prodCount} sản phẩm và ${revCount} đánh giá thật vào SQL Server!`);
      await loadData();
    } catch (err) {
      showToast('Khởi tạo dữ liệu mẫu thất bại: ' + (err?.message || 'Lỗi máy chủ'), 'error');
    } finally {
      setSeeding(false);
    }
  }

  async function handleCreateStore(e) {
    e.preventDefault();
    setFormError('');
    const pid = parseInt(formData.platformId, 10);
    if (!pid || Number.isNaN(pid)) {
      setFormError('Vui lòng chọn sàn TMĐT.');
      return;
    }
    setSubmitting(true);
    try {
      const created = await storeService.createStore({
        platform_id: pid,
        store_name: formData.storeName.trim(),
        store_code_on_platform: formData.storeCodeOnPlatform.trim(),
        access_token: formData.accessToken.trim() || null,
      });

      if (seedSampleData && created?.id) {
        await storeService.seedSampleCatalog({
          storeId: created.id,
          productCount: 5,
          reviewsPerProduct: 20,
          publishEvents: true,
        });
        showToast(`Đã kết nối "${formData.storeName}" và khởi tạo dữ liệu mẫu vào SQL Server!`);
      } else {
        showToast(`Đã kết nối gian hàng "${formData.storeName}" thành công!`);
      }

      setShowModal(false);
      await loadData();
    } catch (err) {
      setFormError(err?.message || 'Không thể kết nối gian hàng.');
    } finally {
      setSubmitting(false);
    }
  }

  async function handleSync(id) {
    try {
      setSyncingId(id);
      await storeService.syncStore(id);
      showToast('Đã đồng bộ dữ liệu gian hàng thành công!');
      await loadData();
    } catch (err) {
      showToast('Đồng bộ thất bại: ' + (err?.message || 'Lỗi máy chủ'), 'error');
    } finally {
      setSyncingId(null);
    }
  }

  async function handleDelete(id) {
    if (!window.confirm('Bạn có chắc chắn muốn ngắt kết nối và xóa gian hàng này?')) return;
    try {
      await storeService.deleteStore(id);
      showToast('Đã ngắt kết nối gian hàng.');
      await loadData();
    } catch (err) {
      showToast('Lỗi ngắt kết nối: ' + (err?.message || 'Lỗi máy chủ'), 'error');
    }
  }

  const platformCards = useMemo(() => {
    const codes = ['SHOPEE', 'LAZADA', 'TIKTOK_SHOP', 'TIKI'];
    return codes.map((code) => {
      const meta = PLATFORM_META[code];
      const matchingStores = stores.filter((s) => s.platformCode === code && s.status === 'CONNECTED');
      const totalReviews = matchingStores.reduce((sum, s) => sum + (s.reviewCount || 0), 0);
      const totalProducts = matchingStores.reduce((sum, s) => sum + (s.productCount || 0), 0);
      return {
        ...meta,
        storeCount: matchingStores.length,
        totalReviews,
        totalProducts,
        isConnected: matchingStores.length > 0,
      };
    });
  }, [stores]);

  return (
    <div style={{ padding: '24px', maxWidth: '1200px', margin: '0 auto' }}>
      {toast && (
        <div
          role="status"
          style={{
            position: 'fixed', top: 24, right: 24, zIndex: 2000,
            maxWidth: 380, padding: '12px 16px', borderRadius: 10,
            background: toast.type === 'error' ? '#fef2f2' : '#f0fdf4',
            color: toast.type === 'error' ? '#b91c1c' : '#166534',
            border: `1px solid ${toast.type === 'error' ? '#fecaca' : '#bbf7d0'}`,
            boxShadow: '0 8px 24px rgba(15, 23, 42, 0.14)',
            fontSize: 13, fontWeight: 500,
          }}
        >
          {toast.message}
        </div>
      )}

      {/* Header */}
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 24, flexWrap: 'wrap', gap: 12 }}>
        <div>
          <h1 style={{ fontSize: 21, fontWeight: 700, margin: 0, color: '#0f172a' }}>Quản lý Kết nối Gian hàng</h1>
          <p style={{ fontSize: 13, color: '#64748b', margin: '4px 0 0' }}>
            Quản lý kết nối API thực tế với các sàn Shopee, Lazada, TikTok Shop, Tiki trên SQL Server
          </p>
        </div>

        <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
          <button
            type="button"
            onClick={handleSeedSampleCatalog}
            disabled={seeding}
            style={{
              display: 'inline-flex', alignItems: 'center', gap: 6,
              background: '#f8fafc', color: '#334155', border: '1px solid #cbd5e1',
              borderRadius: 8, padding: '9px 14px', fontSize: 13, fontWeight: 600, cursor: 'pointer',
            }}
          >
            <Database size={15} />
            {seeding ? 'Đang khởi tạo...' : 'Khởi tạo dữ liệu mẫu'}
          </button>

          <button
            type="button"
            onClick={() => setShowExcelModal(true)}
            style={{
              display: 'inline-flex', alignItems: 'center', gap: 6,
              background: '#10b981', color: '#fff', border: 'none',
              borderRadius: 8, padding: '9px 16px', fontSize: 13, fontWeight: 600, cursor: 'pointer',
            }}
          >
            <FileSpreadsheet size={15} /> Import Excel (.xlsx / .csv)
          </button>

          <button
            type="button"
            onClick={() => openCreateModalForPlatform()}
            style={{
              display: 'inline-flex', alignItems: 'center', gap: 6,
              background: 'linear-gradient(135deg, #4f46e5, #6366f1)', color: '#fff', border: 'none',
              borderRadius: 8, padding: '9px 18px', fontSize: 13, fontWeight: 600, cursor: 'pointer',
            }}
          >
            <Plus size={16} /> Kết nối Gian hàng Mới
          </button>
        </div>
      </div>

      {loadError && (
        <div
          role="alert"
          style={{
            display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12,
            padding: '12px 16px', marginBottom: 20, borderRadius: 10,
            background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13,
          }}
        >
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {loadError}
          </span>
          <button
            type="button"
            onClick={loadData}
            style={{ padding: '6px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}
          >
            Thử lại
          </button>
        </div>
      )}

      {/* Platform Summary Cards */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(250px, 1fr))', gap: 16, marginBottom: 28 }}>
        {platformCards.map((p) => (
          <div
            key={p.code}
            onClick={() => p.isConnected ? navigate(`/products/${p.slug}`) : openCreateModalForPlatform(p.code)}
            style={{
              background: '#fff',
              padding: 20,
              borderRadius: 12,
              border: p.isConnected ? `2px solid ${p.color}` : '1px solid #e2e8f0',
              cursor: 'pointer',
              position: 'relative',
              overflow: 'hidden',
            }}
          >
            <div style={{ position: 'absolute', top: 0, left: 0, right: 0, height: 4, background: p.isConnected ? p.gradient : '#e2e8f0' }} />
            <div style={{ display: 'flex', alignItems: 'center', gap: 12, marginBottom: 14 }}>
              <div style={{ width: 42, height: 42, borderRadius: 10, background: p.isConnected ? p.gradient : '#f1f5f9', display: 'grid', placeItems: 'center', fontSize: 20 }}>
                {p.icon}
              </div>
              <div>
                <strong style={{ fontSize: 14.5, color: '#0f172a', display: 'block' }}>{p.name}</strong>
                <span style={{
                  fontSize: 11, padding: '2px 8px', borderRadius: 999,
                  background: p.isConnected ? '#dcfce7' : '#f1f5f9',
                  color: p.isConnected ? '#166534' : '#64748b', fontWeight: 600,
                }}>
                  {p.isConnected ? `Đã kết nối · ${p.storeCount} shop` : 'Chưa kết nối'}
                </span>
              </div>
            </div>

            {p.isConnected ? (
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', fontSize: 12.5, color: '#475569', borderTop: '1px solid #f1f5f9', paddingTop: 12 }}>
                <span>{p.totalProducts} sản phẩm · {p.totalReviews} đánh giá</span>
                <span style={{ color: p.color, fontWeight: 600, display: 'inline-flex', alignItems: 'center', gap: 2 }}>
                  Xem SP <ChevronRight size={14} />
                </span>
              </div>
            ) : (
              <p style={{ fontSize: 12, color: '#64748b', margin: 0, lineHeight: 1.5 }}>{p.description}</p>
            )}
          </div>
        ))}
      </div>

      {/* Connected Stores Table or Empty State */}
      <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>Danh sách Gian hàng đã kết nối</h2>
      <div style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', overflow: 'hidden' }}>
        {loading ? (
          <div style={{ padding: 40, textAlign: 'center', color: '#64748b' }}>Đang tải danh sách gian hàng...</div>
        ) : stores.length === 0 ? (
          <div data-testid="connect-empty-state" style={{ padding: '48px 24px', textAlign: 'center' }}>
            <Store size={40} style={{ color: '#94a3b8', marginBottom: 12 }} />
            <h3 style={{ margin: '0 0 8px', fontSize: 16, color: '#0f172a' }}>Chưa có gian hàng nào được kết nối</h3>
            <p style={{ margin: '0 auto 20px', maxWidth: 460, fontSize: 13, color: '#64748b', lineHeight: 1.6 }}>
              Hãy kết nối gian hàng TMĐT đầu tiên của bạn, tải lên file Excel đánh giá, hoặc khởi tạo bộ dữ liệu mẫu trực tiếp vào SQL Server để bắt đầu phân tích.
            </p>
            <div style={{ display: 'inline-flex', gap: 10, flexWrap: 'wrap', justifyContent: 'center' }}>
              <button
                type="button"
                onClick={handleSeedSampleCatalog}
                disabled={seeding}
                style={{ padding: '9px 16px', borderRadius: 8, border: '1px solid #cbd5e1', background: '#fff', color: '#0f172a', fontWeight: 600, fontSize: 13, cursor: 'pointer' }}
              >
                {seeding ? 'Đang tạo dữ liệu mẫu...' : 'Khởi tạo dữ liệu mẫu'}
              </button>
              <button
                type="button"
                onClick={() => openCreateModalForPlatform()}
                style={{ padding: '9px 18px', borderRadius: 8, border: 'none', background: '#4f46e5', color: '#fff', fontWeight: 600, fontSize: 13, cursor: 'pointer' }}
              >
                + Kết nối Gian hàng
              </button>
            </div>
          </div>
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 13 }}>
              <thead>
                <tr style={{ background: '#f8fafc', borderBottom: '1px solid #e2e8f0', textAlign: 'left', color: '#64748b' }}>
                  <th style={{ padding: '12px 16px' }}>Tên Gian Hàng</th>
                  <th style={{ padding: '12px 16px' }}>Sàn TMĐT</th>
                  <th style={{ padding: '12px 16px' }}>Mã trên sàn</th>
                  <th style={{ padding: '12px 16px' }}>Trạng thái</th>
                  <th style={{ padding: '12px 16px' }}>Quy mô</th>
                  <th style={{ padding: '12px 16px' }}>Đồng bộ gần nhất</th>
                  <th style={{ padding: '12px 16px', textAlign: 'right' }}>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {stores.map((s) => (
                  <tr key={s.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                    <td style={{ padding: '12px 16px', fontWeight: 600 }}>
                      <button
                        type="button"
                        onClick={() => navigate(`/products/store/${s.id}`)}
                        style={{ border: 'none', background: 'none', padding: 0, color: '#4f46e5', fontWeight: 600, cursor: 'pointer' }}
                      >
                        {s.storeName}
                      </button>
                    </td>
                    <td style={{ padding: '12px 16px', color: '#334155' }}>{s.platformName}</td>
                    <td style={{ padding: '12px 16px', color: '#64748b', fontFamily: 'monospace' }}>{s.storeCodeOnPlatform}</td>
                    <td style={{ padding: '12px 16px' }}>
                      <span style={{
                        display: 'inline-flex', alignItems: 'center', gap: 4,
                        padding: '2px 8px', borderRadius: 999, fontSize: 11, fontWeight: 600,
                        background: s.status === 'CONNECTED' ? '#dcfce7' : '#fee2e2',
                        color: s.status === 'CONNECTED' ? '#15803d' : '#b91c1c',
                      }}>
                        {s.status === 'CONNECTED' ? <CheckCircle2 size={12} /> : <AlertTriangle size={12} />}
                        {s.status}
                      </span>
                    </td>
                    <td style={{ padding: '12px 16px', color: '#64748b' }}>
                      {s.productCount} SP · {s.reviewCount} ĐG
                    </td>
                    <td style={{ padding: '12px 16px', color: '#64748b' }}>
                      {s.lastSyncedAt ? new Date(s.lastSyncedAt).toLocaleString('vi-VN') : 'Chưa đồng bộ'}
                    </td>
                    <td style={{ padding: '12px 16px', textAlign: 'right', whiteSpace: 'nowrap' }}>
                      <button
                        type="button"
                        onClick={() => handleSync(s.id)}
                        disabled={syncingId === s.id}
                        title="Đồng bộ ngay"
                        style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#4f46e5', marginRight: 12 }}
                      >
                        <RefreshCw size={15} className={syncingId === s.id ? 'spin' : ''} />
                      </button>
                      <button
                        type="button"
                        onClick={() => handleDelete(s.id)}
                        title="Ngắt kết nối"
                        style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#ef4444' }}
                      >
                        <Trash2 size={15} />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Create Store Modal */}
      {showModal && (
        <div
          style={{ position: 'fixed', inset: 0, background: 'rgba(15,23,42,0.5)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1100, padding: 16 }}
          onClick={(e) => e.target === e.currentTarget && setShowModal(false)}
        >
          <div style={{ background: '#fff', borderRadius: 14, width: '100%', maxWidth: 460, padding: 24 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700, color: '#0f172a' }}>Kết nối Gian hàng Mới</h3>
              <button type="button" onClick={() => setShowModal(false)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#64748b' }}>
                <X size={18} />
              </button>
            </div>

            {formError && (
              <div role="alert" style={{ padding: '10px 12px', marginBottom: 14, borderRadius: 8, background: '#fef2f2', color: '#b91c1c', fontSize: 12.5 }}>
                {formError}
              </div>
            )}

            <form onSubmit={handleCreateStore}>
              <div style={{ marginBottom: 14 }}>
                <label style={{ display: 'block', fontSize: 12.5, fontWeight: 600, color: '#334155', marginBottom: 6 }}>Sàn TMĐT</label>
                <select
                  required
                  value={formData.platformId}
                  onChange={(e) => setFormData({ ...formData, platformId: e.target.value })}
                  style={{ width: '100%', padding: '9px 12px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
                >
                  <option value="">-- Chọn sàn TMĐT --</option>
                  {platforms.map((p) => (
                    <option key={p.id} value={p.id}>{p.name}</option>
                  ))}
                </select>
              </div>

              <div style={{ marginBottom: 14 }}>
                <label style={{ display: 'block', fontSize: 12.5, fontWeight: 600, color: '#334155', marginBottom: 6 }}>Tên Gian hàng</label>
                <input
                  type="text"
                  required
                  placeholder="Ví dụ: HIGEN Official Store"
                  value={formData.storeName}
                  onChange={(e) => setFormData({ ...formData, storeName: e.target.value })}
                  style={{ width: '100%', padding: '9px 12px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
                />
              </div>

              <div style={{ marginBottom: 14 }}>
                <label style={{ display: 'block', fontSize: 12.5, fontWeight: 600, color: '#334155', marginBottom: 6 }}>Mã Shop trên Sàn (Shop ID / Code)</label>
                <input
                  type="text"
                  required
                  placeholder="Ví dụ: SHOPEE_VN_10293"
                  value={formData.storeCodeOnPlatform}
                  onChange={(e) => setFormData({ ...formData, storeCodeOnPlatform: e.target.value })}
                  style={{ width: '100%', padding: '9px 12px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
                />
              </div>

              <div style={{ marginBottom: 14 }}>
                <label style={{ display: 'block', fontSize: 12.5, fontWeight: 600, color: '#334155', marginBottom: 6 }}>Access Token OAuth (tùy chọn)</label>
                <input
                  type="password"
                  placeholder="Nhập OAuth Access Token từ sàn (sẽ được mã hóa)"
                  value={formData.accessToken}
                  onChange={(e) => setFormData({ ...formData, accessToken: e.target.value })}
                  style={{ width: '100%', padding: '9px 12px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
                />
              </div>

              <label style={{ display: 'flex', alignItems: 'center', gap: 8, fontSize: 12.5, color: '#475569', marginBottom: 18, cursor: 'pointer' }}>
                <input
                  type="checkbox"
                  checked={seedSampleData}
                  onChange={(e) => setSeedSampleData(e.target.checked)}
                />
                Khởi tạo kèm 5 sản phẩm & 100 đánh giá mẫu cho gian hàng này
              </label>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
                <button type="button" onClick={() => setShowModal(false)} style={{ padding: '9px 16px', borderRadius: 8, border: '1px solid #cbd5e1', background: '#fff', fontSize: 13, cursor: 'pointer' }}>
                  Hủy
                </button>
                <button type="submit" disabled={submitting} style={{ padding: '9px 18px', borderRadius: 8, border: 'none', background: '#4f46e5', color: '#fff', fontWeight: 600, fontSize: 13, cursor: 'pointer' }}>
                  {submitting ? 'Đang kết nối...' : 'Lưu Kết nối'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      <ExcelUploadModal
        isOpen={showExcelModal}
        onClose={() => setShowExcelModal(false)}
        onUploadSuccess={() => {
          setShowExcelModal(false);
          loadData();
        }}
      />
    </div>
  );
}
