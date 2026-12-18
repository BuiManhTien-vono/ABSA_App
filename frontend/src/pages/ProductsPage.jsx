import { useEffect, useMemo, useState } from 'react';
import { useNavigate, Link, useSearchParams } from 'react-router-dom';
import {
  Package, Store, ChevronRight, ShoppingBag, BarChart3, Search, X, Star, Database, AlertCircle, MessageSquare
} from 'lucide-react';
import storeService from '../services/storeService';
import productService from '../services/productService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import { useGlobalFilter } from '../context/GlobalFilterContext';
import ProductThumbnail from '../components/common/ProductThumbnail';

const PLATFORM_STYLE = {
  SHOPEE: { name: 'Shopee Việt Nam', shortName: 'Shopee', slug: 'shopee', icon: '🛒', color: '#ee4d2d', bg: '#fff1ed' },
  LAZADA: { name: 'Lazada Việt Nam', shortName: 'Lazada', slug: 'lazada', icon: '🏪', color: '#1d4ed8', bg: '#eff6ff' },
  TIKI: { name: 'Tiki Việt Nam', shortName: 'Tiki', slug: 'tiki', icon: '📘', color: '#0284c7', bg: '#e0f2fe' },
  TIKTOK_SHOP: { name: 'TikTok Shop Việt Nam', shortName: 'TikTok Shop', slug: 'tiktok-shop', icon: '🎵', color: '#111827', bg: '#f1f5f9' },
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
    imageUrl: p.imageUrl ?? p.image_url ?? '',
    reviewCount: p.reviewCount ?? p.review_count ?? 0,
    averageRating: Number(p.averageRating ?? p.average_rating ?? 0),
  };
}

export default function ProductsPage() {
  const navigate = useNavigate();
  const queryClient = useAppQueryClient();
  const { activePlatformCodes } = useGlobalFilter();
  const [searchParams, setSearchParams] = useSearchParams();
  const searchQuery = (searchParams.get('search') || '').trim();

  const [seeding, setSeeding] = useState(false);
  const [actionError, setActionError] = useState('');
  const [localSearch, setLocalSearch] = useState(searchQuery);
  const [selectedPlatform, setSelectedPlatform] = useState('ALL');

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

  const stores = useMemo(
    () => (storesQuery.data?.items || [])
      .map(normalizeStore)
      .filter((s) => !s.platformCode || activePlatformCodes.has(s.platformCode)),
    [storesQuery.data, activePlatformCodes]
  );
  const products = useMemo(
    () => (productsQuery.data?.items || [])
      .map(normalizeProduct)
      .filter((p) => !p.platformCode || activePlatformCodes.has(p.platformCode)),
    [productsQuery.data, activePlatformCodes]
  );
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

  // Group products by storeId for mini thumbnail previews and average rating per shop
  const productsByStore = useMemo(() => {
    const map = new Map();
    products.forEach((p) => {
      if (!p.storeId) return;
      if (!map.has(p.storeId)) map.set(p.storeId, []);
      map.get(p.storeId).push(p);
    });
    return map;
  }, [products]);

  const platformGroups = useMemo(() => {
    const map = new Map();
    stores.forEach((st) => {
      const code = st.platformCode || 'OTHER';
      if (!map.has(code)) {
        const meta = PLATFORM_STYLE[code] || {
          name: st.platformName,
          shortName: st.platformName,
          slug: code.toLowerCase(),
          icon: '🏬',
          color: '#4f46e5',
          bg: '#eef2ff',
        };
        map.set(code, { code, ...meta, stores: [], productCount: 0, reviewCount: 0 });
      }
      const grp = map.get(code);
      grp.stores.push(st);
      grp.productCount += st.productCount || 0;
      grp.reviewCount += st.reviewCount || 0;
    });
    return Array.from(map.values());
  }, [stores]);

  const visibleStores = useMemo(() => {
    const q = searchQuery.toLowerCase();
    return stores.filter((st) => {
      if (selectedPlatform !== 'ALL' && st.platformCode !== selectedPlatform) return false;
      if (!q) return true;
      return (
        st.storeName.toLowerCase().includes(q) ||
        st.storeCodeOnPlatform.toLowerCase().includes(q) ||
        st.platformName.toLowerCase().includes(q)
      );
    });
  }, [stores, selectedPlatform, searchQuery]);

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
          <h1 style={{ fontSize: 22, fontWeight: 700, margin: 0, color: '#0f172a' }}>Quản lý Sản phẩm theo Gian hàng</h1>
          <p style={{ fontSize: 13, color: '#64748b', margin: '4px 0 0' }}>
            Chọn gian hàng để xem danh sách sản phẩm và chi tiết đánh giá ABSA của từng shop
          </p>
        </div>

        <form onSubmit={handleSearchSubmit} style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
          <div style={{ position: 'relative' }}>
            <Search size={15} style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', color: '#94a3b8' }} />
            <input
              type="text"
              placeholder="Tìm theo tên shop, sản phẩm hoặc SKU..."
              value={localSearch}
              onChange={(e) => setLocalSearch(e.target.value)}
              style={{ padding: '8px 12px 8px 32px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13, minWidth: 270 }}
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
          <button type="button" onClick={() => loadData()} style={{ padding: '6px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}>
            Thử lại
          </button>
        </div>
      )}

      {/* Summary Stats */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 14, marginBottom: 24 }}>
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
        <div style={{ padding: 48, textAlign: 'center', color: '#64748b' }}>Đang tải danh sách gian hàng...</div>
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
          {/* Platform Filter Tabs */}
          {platformGroups.length > 0 && (
            <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 20 }}>
              <button
                type="button"
                onClick={() => setSelectedPlatform('ALL')}
                style={{
                  padding: '7px 14px',
                  borderRadius: 999,
                  border: '1px solid',
                  borderColor: selectedPlatform === 'ALL' ? '#4f46e5' : '#e2e8f0',
                  background: selectedPlatform === 'ALL' ? '#4f46e5' : '#fff',
                  color: selectedPlatform === 'ALL' ? '#fff' : '#334155',
                  fontSize: 13,
                  fontWeight: 600,
                  cursor: 'pointer',
                }}
              >
                Tất cả sàn ({stores.length} shop)
              </button>
              {platformGroups.map((grp) => {
                const active = selectedPlatform === grp.code;
                return (
                  <button
                    key={grp.code}
                    type="button"
                    onClick={() => setSelectedPlatform(grp.code)}
                    style={{
                      padding: '7px 14px',
                      borderRadius: 999,
                      border: '1px solid',
                      borderColor: active ? grp.color : '#e2e8f0',
                      background: active ? grp.color : '#fff',
                      color: active ? '#fff' : '#334155',
                      fontSize: 13,
                      fontWeight: 600,
                      cursor: 'pointer',
                    }}
                  >
                    {grp.icon} {grp.shortName} ({grp.stores.length})
                  </button>
                );
              })}
            </div>
          )}

          {/* Shops Grid (Primary view: Click a shop to view its products) */}
          <div style={{ marginBottom: searchQuery ? 28 : 0 }}>
            <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>
              Danh sách Gian hàng ({visibleStores.length})
            </h2>
            {visibleStores.length === 0 ? (
              <div style={{ background: '#fff', padding: 32, borderRadius: 12, border: '1px solid #e2e8f0', textAlign: 'center', color: '#64748b', fontSize: 13 }}>
                Không có gian hàng nào khớp điều kiện lọc.
              </div>
            ) : (
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(330px, 1fr))', gap: 16 }}>
                {visibleStores.map((st) => {
                  const pStyle = PLATFORM_STYLE[st.platformCode] || {
                    shortName: st.platformName,
                    icon: '🏬',
                    color: '#4f46e5',
                    bg: '#eef2ff',
                  };
                  const shopProducts = productsByStore.get(st.id) || [];
                  const previewProducts = shopProducts.slice(0, 4);
                  const ratedProducts = shopProducts.filter((p) => p.averageRating > 0);
                  const avgShopRating = ratedProducts.length > 0
                    ? ratedProducts.reduce((sum, p) => sum + p.averageRating, 0) / ratedProducts.length
                    : 0;

                  return (
                    <div
                      key={st.id}
                      data-testid={`shop-card-${st.id}`}
                      onClick={() => navigate(`/products/store/${st.id}`)}
                      style={{
                        background: '#fff',
                        borderRadius: 14,
                        border: '1px solid #e2e8f0',
                        padding: 18,
                        cursor: 'pointer',
                        display: 'flex',
                        flexDirection: 'column',
                        justifyContent: 'space-between',
                        gap: 14,
                        transition: 'border-color 0.15s, box-shadow 0.15s',
                      }}
                    >
                      <div>
                        {/* Top badges */}
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10 }}>
                          <span
                            style={{
                              fontSize: 11.5,
                              fontWeight: 700,
                              padding: '3px 10px',
                              borderRadius: 999,
                              background: pStyle.bg,
                              color: pStyle.color,
                            }}
                          >
                            {pStyle.icon} {pStyle.shortName}
                          </span>
                          <span
                            style={{
                              fontSize: 11,
                              fontWeight: 600,
                              padding: '2px 8px',
                              borderRadius: 999,
                              background: st.status === 'CONNECTED' ? '#dcfce7' : '#f1f5f9',
                              color: st.status === 'CONNECTED' ? '#15803d' : '#64748b',
                            }}
                          >
                            {st.status === 'CONNECTED' ? '● Đang kết nối' : st.status}
                          </span>
                        </div>

                        {/* Store Title & Code */}
                        <div style={{ display: 'flex', alignItems: 'center', gap: 10, marginBottom: 4 }}>
                          <div
                            style={{
                              width: 38,
                              height: 38,
                              borderRadius: 10,
                              background: pStyle.bg,
                              color: pStyle.color,
                              display: 'grid',
                              placeItems: 'center',
                              flexShrink: 0,
                            }}
                          >
                            <Store size={18} />
                          </div>
                          <div style={{ minWidth: 0 }}>
                            <h3 style={{ fontSize: 15.5, fontWeight: 700, color: '#0f172a', margin: 0, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                              {st.storeName}
                            </h3>
                            <div style={{ fontSize: 11.5, color: '#94a3b8', fontFamily: 'monospace' }}>
                              {st.storeCodeOnPlatform}
                            </div>
                          </div>
                        </div>

                        {/* Mini product image strip */}
                        {previewProducts.length > 0 && (
                          <div style={{ display: 'flex', gap: 8, marginTop: 14 }}>
                            {previewProducts.map((prod) => (
                              <ProductThumbnail
                                key={prod.id}
                                src={prod.imageUrl}
                                alt={prod.name}
                                width={64}
                                height={64}
                                borderRadius={8}
                              />
                            ))}
                          </div>
                        )}
                      </div>

                      {/* Footer stats + CTA */}
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', borderTop: '1px solid #f1f5f9', paddingTop: 12, fontSize: 12.5 }}>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 12, color: '#475569' }}>
                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4, fontWeight: 600 }}>
                            <Package size={14} color="#4f46e5" /> {st.productCount || shopProducts.length} SP
                          </span>
                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                            <MessageSquare size={14} color="#64748b" /> {st.reviewCount}
                          </span>
                          {avgShopRating > 0 && (
                            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 3, color: '#d97706', fontWeight: 600 }}>
                              <Star size={13} fill="#d97706" /> {avgShopRating.toFixed(1)}
                            </span>
                          )}
                        </div>

                        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4, color: '#4f46e5', fontWeight: 700 }}>
                          Xem sản phẩm <ChevronRight size={15} />
                        </span>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          {/* Search results for individual products ONLY when user explicitly searches */}
          {searchQuery && (
            <div>
              <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>
                Sản phẩm khớp từ khóa "{searchQuery}" ({products.length})
              </h2>
              {products.length === 0 ? (
                <div style={{ background: '#fff', padding: 32, borderRadius: 12, border: '1px solid #e2e8f0', textAlign: 'center', color: '#64748b', fontSize: 13 }}>
                  Không tìm thấy sản phẩm nào khớp từ khóa.
                </div>
              ) : (
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 14 }}>
                  {products.map((prod) => (
                    <div
                      key={prod.id}
                      onClick={() => navigate(`/products/store/${prod.storeId}/${prod.id}`)}
                      style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: 16, cursor: 'pointer' }}
                    >
                      <ProductThumbnail src={prod.imageUrl} alt={prod.name} height={160} style={{ marginBottom: 12 }} />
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
          )}
        </>
      )}
    </div>
  );
}
