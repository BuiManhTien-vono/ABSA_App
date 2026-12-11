import { useEffect, useMemo, useState } from 'react';
import { useNavigate, Link, useSearchParams } from 'react-router-dom';
import {
  Package, Store, ChevronRight, ShoppingBag, BarChart3, Search, X, Star, Database, AlertCircle
} from 'lucide-react';
import storeService from '../services/storeService';
import productService from '../services/productService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';

const PLATFORM_STYLE = {
  SHOPEE: { name: 'Shopee Việt Nam', slug: 'shopee', icon: '🛒', color: '#ee4d2d' },
  LAZADA: { name: 'Lazada Việt Nam', slug: 'lazada', icon: '🏪', color: '#0f146d' },
  TIKI: { name: 'Tiki Việt Nam', slug: 'tiki', icon: '📘', color: '#0b74e5' },
  TIKTOK_SHOP: { name: 'TikTok Shop Việt Nam', slug: 'tiktok-shop', icon: '🎵', color: '#111827' },
};

function normalizeStore(s) {
  const code = String(s.platformCode ?? s.platform_code ?? '').toUpperCase();
  return {
    id: s.id,
    storeName: s.storeName ?? s.store_name ?? '',
    platformCode: code,
    platformName: s.platformName ?? s.platform_name ?? PLATFORM_STYLE[code]?.name ?? 'Sàn TMĐT',
    storeCodeOnPlatform: s.storeCodeOnPlatform ?? s.store_code_on_platform ?? '',
    status: String(s.status ?? 'CONNECTED').toUpperCase(),
    productCount: s.productCount ?? s.product_count ?? 0,
    reviewCount: s.reviewCount ?? s.review_count ?? 0,
  };
}

function normalizeProduct(p) {
  const code = String(p.platformCode ?? p.platform_code ?? '').toUpperCase();
  return {
    id: p.id,
    storeId: p.storeId ?? p.store_id,
    storeName: p.storeName ?? p.store_name ?? 'Gian hàng',
    platformCode: code,
    sku: p.sku ?? '',
    name: p.name ?? '',
    categoryName: p.categoryName ?? p.category_name ?? 'Tổng hợp',
    reviewCount: p.reviewCount ?? p.review_count ?? 0,
    averageRating: Number(p.averageRating ?? p.average_rating ?? 0),
  };
}

export default function ProductsPage() {
  const navigate = useNavigate();
  const queryClient = useAppQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const searchQuery = (searchParams.get('search') || '').trim();

  const [seeding, setSeeding] = useState(false);
  const [actionError, setActionError] = useState('');
  const [localSearch, setLocalSearch] = useState(searchQuery);

  useEffect(() => {
    setLocalSearch(searchQuery);
  }, [searchQuery]);

  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 100 }),
  });

  const productsQuery = useAppQuery({
    queryKey: ['products', searchQuery],
    queryFn: () => productService.getProducts({ page: 1, pageSize: 100, search: searchQuery || undefined }),
  });

  const stores = useMemo(() => (storesQuery.data?.items || []).map(normalizeStore), [storesQuery.data]);
  const products = useMemo(() => (productsQuery.data?.items || []).map(normalizeProduct), [productsQuery.data]);
  const loading = storesQuery.isLoading || productsQuery.isLoading;
  const error = actionError || (storesQuery.error || productsQuery.error)?.message || '';

  async function loadData() {
    setActionError('');
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['stores'] }),
      queryClient.invalidateQueries({ queryKey: ['products'] }),
    ]);
  }

  async function handleSeedSampleCatalog() {
    try {
      setSeeding(true);
      setActionError('');
      await storeService.seedSampleCatalog({ productCount: 5, reviewsPerProduct: 20, publishEvents: true });
      await loadData();
      queryClient.invalidateQueries({ queryKey: ['dashboard'] });
    } catch (err) {
      setActionError('Khởi tạo dữ liệu mẫu thất bại: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setSeeding(false);
    }
  }

  const platformGroups = useMemo(() => {
    const map = new Map();
    stores.forEach((st) => {
      const code = st.platformCode || 'OTHER';
      if (!map.has(code)) {
        const meta = PLATFORM_STYLE[code] || { name: st.platformName, slug: code.toLowerCase(), icon: '🏬', color: '#4f46e5' };
        map.set(code, { code, ...meta, stores: [], productCount: 0, reviewCount: 0 });
      }
      const grp = map.get(code);
      grp.stores.push(st);
      grp.productCount += st.productCount || 0;
      grp.reviewCount += st.reviewCount || 0;
    });
    return Array.from(map.values());
  }, [stores]);

  const totalProducts = stores.reduce((sum, s) => sum + (s.productCount || 0), 0) || products.length;
  const totalReviews = stores.reduce((sum, s) => sum + (s.reviewCount || 0), 0);

  const handleSearchSubmit = (e) => {
    e.preventDefault();
    const q = localSearch.trim();
    setSearchParams(q ? { search: q } : {});
  };

  return (
    <div style={{ padding: 24, maxWidth: 1200, margin: '0 auto' }}>
      {/* Header */}
      <div style={{ marginBottom: 24, display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: 16 }}>
        <div>
          <h1 style={{ fontSize: 22, fontWeight: 700, margin: 0, color: '#0f172a' }}>Quản lý Sản phẩm</h1>
          <p style={{ fontSize: 13, color: '#64748b', margin: '4px 0 0' }}>
            Theo dõi danh mục sản phẩm và chất lượng đánh giá đồng bộ từ SQL Server
          </p>
        </div>

        <form onSubmit={handleSearchSubmit} style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
          <div style={{ position: 'relative' }}>
            <Search size={15} style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', color: '#94a3b8' }} />
            <input
              type="text"
              placeholder="Tìm theo tên sản phẩm hoặc SKU..."
              value={localSearch}
              onChange={(e) => setLocalSearch(e.target.value)}
              style={{ padding: '8px 12px 8px 32px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13, minWidth: 250 }}
            />
          </div>
          {searchQuery && (
            <button
              type="button"
              onClick={() => { setLocalSearch(''); setSearchParams({}); }}
              style={{ padding: '8px 10px', borderRadius: 8, border: '1px solid #cbd5e1', background: '#fff', cursor: 'pointer' }}
              title="Xóa tìm kiếm"
            >
              <X size={14} />
            </button>
          )}
        </form>
      </div>

      {error && (
        <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '12px 16px', marginBottom: 20, borderRadius: 10, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {error}
          </span>
          <button type="button" onClick={() => loadData(searchQuery)} style={{ padding: '6px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}>
            Thử lại
          </button>
        </div>
      )}

      {/* Summary Stats */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 14, marginBottom: 28 }}>
        <div style={{ background: '#fff', padding: 18, borderRadius: 12, border: '1px solid #e2e8f0' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 6, color: '#4f46e5', fontSize: 12, fontWeight: 600 }}>
            <ShoppingBag size={16} /> Gian hàng kết nối
          </div>
          <div style={{ fontSize: 24, fontWeight: 700, color: '#0f172a' }}>{stores.length}</div>
        </div>
        <div style={{ background: '#fff', padding: 18, borderRadius: 12, border: '1px solid #e2e8f0' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 6, color: '#0284c7', fontSize: 12, fontWeight: 600 }}>
            <Package size={16} /> Sản phẩm đồng bộ
          </div>
          <div style={{ fontSize: 24, fontWeight: 700, color: '#0f172a' }}>{totalProducts.toLocaleString('vi-VN')}</div>
        </div>
        <div style={{ background: '#fff', padding: 18, borderRadius: 12, border: '1px solid #e2e8f0' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 6, color: '#059669', fontSize: 12, fontWeight: 600 }}>
            <BarChart3 size={16} /> Tổng đánh giá
          </div>
          <div style={{ fontSize: 24, fontWeight: 700, color: '#0f172a' }}>{totalReviews.toLocaleString('vi-VN')}</div>
        </div>
      </div>

      {loading ? (
        <div style={{ padding: 48, textAlign: 'center', color: '#64748b' }}>Đang tải danh sách sản phẩm...</div>
      ) : stores.length === 0 && products.length === 0 ? (
        <div data-testid="products-empty-state" style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: '48px 24px', textAlign: 'center' }}>
          <Package size={42} style={{ color: '#94a3b8', marginBottom: 12 }} />
          <h3 style={{ margin: '0 0 8px', fontSize: 16, color: '#0f172a' }}>Chưa có sản phẩm nào trong hệ thống</h3>
          <p style={{ margin: '0 auto 20px', maxWidth: 460, fontSize: 13, color: '#64748b', lineHeight: 1.6 }}>
            Kết nối gian hàng hoặc khởi tạo bộ dữ liệu mẫu thật vào SQL Server để xem danh mục sản phẩm và phân tích ABSA.
          </p>
          <div style={{ display: 'inline-flex', gap: 10, flexWrap: 'wrap', justifyContent: 'center' }}>
            <button
              type="button"
              onClick={handleSeedSampleCatalog}
              disabled={seeding}
              style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '9px 16px', borderRadius: 8, border: '1px solid #cbd5e1', background: '#fff', color: '#0f172a', fontWeight: 600, fontSize: 13, cursor: 'pointer' }}
            >
              <Database size={15} />
              {seeding ? 'Đang khởi tạo...' : 'Khởi tạo dữ liệu mẫu'}
            </button>
            <Link
              to="/connect"
              style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '9px 18px', borderRadius: 8, background: '#4f46e5', color: '#fff', textDecoration: 'none', fontWeight: 600, fontSize: 13 }}
            >
              <Store size={15} /> Kết nối Gian hàng
            </Link>
          </div>
        </div>
      ) : (
        <>
          {/* Platform Groups */}
          {!searchQuery && platformGroups.length > 0 && (
            <div style={{ marginBottom: 28 }}>
              <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>Theo Sàn TMĐT</h2>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(260px, 1fr))', gap: 14 }}>
                {platformGroups.map((grp) => (
                  <div
                    key={grp.code}
                    onClick={() => navigate(`/products/${grp.slug}`)}
                    style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: 18, cursor: 'pointer' }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10 }}>
                      <span style={{ fontSize: 15, fontWeight: 700, color: '#0f172a' }}>{grp.icon} {grp.name}</span>
                      <ChevronRight size={16} style={{ color: '#94a3b8' }} />
                    </div>
                    <div style={{ fontSize: 12.5, color: '#64748b' }}>
                      {grp.stores.length} gian hàng · {grp.productCount} sản phẩm · {grp.reviewCount} đánh giá
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* Products List */}
          <div>
            <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>
              {searchQuery ? `Kết quả tìm kiếm "${searchQuery}" (${products.length})` : `Danh sách Sản phẩm (${products.length})`}
            </h2>
            {products.length === 0 ? (
              <div style={{ background: '#fff', padding: 36, borderRadius: 12, border: '1px solid #e2e8f0', textAlign: 'center', color: '#64748b', fontSize: 13 }}>
                Không tìm thấy sản phẩm nào khớp điều kiện lọc.
              </div>
            ) : (
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 14 }}>
                {products.map((prod) => (
                  <div
                    key={prod.id}
                    onClick={() => navigate(`/products/store/${prod.storeId}/${prod.id}`)}
                    style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: 16, cursor: 'pointer' }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8 }}>
                      <span style={{ fontSize: 11, fontWeight: 700, padding: '2px 8px', borderRadius: 999, background: '#eef2ff', color: '#4338ca' }}>
                        {prod.platformCode || 'API'} · {prod.categoryName}
                      </span>
                      <span style={{ fontSize: 11, color: '#94a3b8', fontFamily: 'monospace' }}>{prod.sku}</span>
                    </div>
                    <h4 style={{ fontSize: 14, fontWeight: 600, color: '#0f172a', margin: '0 0 10px' }}>{prod.name}</h4>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', fontSize: 12, color: '#64748b', borderTop: '1px solid #f1f5f9', paddingTop: 10 }}>
                      <span>{prod.storeName}</span>
                      <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4, fontWeight: 600, color: '#d97706' }}>
                        <Star size={13} fill="#d97706" /> {prod.averageRating.toFixed(1)} ({prod.reviewCount})
                      </span>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
