import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, ChevronRight, Database, MessageSquare, Package, Search, Star, Store } from 'lucide-react';
import storeService from '../services/storeService';
import productService from '../services/productService';
import ProductThumbnail from '../components/common/ProductThumbnail';
import './PlatformProductsPage.css';

function normalizeCode(code) {
  return String(code || '').toUpperCase().replace(/-/g, '_');
}

const PLATFORM_LABELS = {
  SHOPEE: { name: 'Shopee Việt Nam', icon: '🛒', color: '#ee4d2d', bg: '#fff1ed' },
  LAZADA: { name: 'Lazada Việt Nam', icon: '🏪', color: '#1d4ed8', bg: '#eff6ff' },
  TIKTOK_SHOP: { name: 'TikTok Shop Việt Nam', icon: '🎵', color: '#111827', bg: '#f1f5f9' },
  TIKI: { name: 'Tiki Việt Nam', icon: '📘', color: '#0284c7', bg: '#e0f2fe' },
};

export default function PlatformProductsPage() {
  const { platformCode: routePlatformCode } = useParams();
  const navigate = useNavigate();
  const targetCode = normalizeCode(routePlatformCode);
  const meta = PLATFORM_LABELS[targetCode] || { name: routePlatformCode || 'Sàn TMĐT', icon: '🏬', color: '#4f46e5', bg: '#eef2ff' };

  const [stores, setStores] = useState([]);
  const [products, setProducts] = useState([]);
  const [loading, setLoading] = useState(true);
  const [seeding, setSeeding] = useState(false);
  const [search, setSearch] = useState('');

  async function loadPlatformData() {
    try {
      setLoading(true);
      const [sRes, pRes] = await Promise.all([
        storeService.getStores({ pageSize: 100 }),
        productService.getProducts({ page: 1, pageSize: 100 }),
      ]);
      const allStores = (sRes?.items || []).map((s) => ({
        id: s.id,
        storeName: s.storeName ?? s.store_name ?? '',
        storeCodeOnPlatform: s.storeCodeOnPlatform ?? s.store_code_on_platform ?? '',
        status: String(s.status ?? 'CONNECTED').toUpperCase(),
        platformCode: normalizeCode(s.platformCode ?? s.platform_code),
        productCount: s.productCount ?? s.product_count ?? 0,
        reviewCount: s.reviewCount ?? s.review_count ?? 0,
      }));
      const matchedStores = allStores.filter((s) => !targetCode || s.platformCode === targetCode);
      const matchedStoreIds = new Set(matchedStores.map((s) => s.id));

      const allProducts = (pRes?.items || []).map((p) => ({
        id: p.id,
        storeId: p.storeId ?? p.store_id,
        storeName: p.storeName ?? p.store_name ?? '',
        platformCode: normalizeCode(p.platformCode ?? p.platform_code),
        sku: p.sku ?? '',
        name: p.name ?? '',
        categoryName: p.categoryName ?? p.category_name ?? 'Tổng hợp',
        imageUrl: p.imageUrl ?? p.image_url ?? '',
        reviewCount: p.reviewCount ?? p.review_count ?? 0,
        averageRating: Number(p.averageRating ?? p.average_rating ?? 0),
      }));

      setStores(matchedStores);
      setProducts(allProducts.filter((p) => !targetCode || p.platformCode === targetCode || matchedStoreIds.has(p.storeId)));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    loadPlatformData();
  }, [targetCode]);

  async function handleSeed() {
    try {
      setSeeding(true);
      const targetStoreId = stores[0]?.id;
      await storeService.seedSampleCatalog({
        productCount: 5,
        reviewsPerProduct: 20,
        storeId: targetStoreId,
        publishEvents: true,
      });
      await loadPlatformData();
    } finally {
      setSeeding(false);
    }
  }

  const productsByStore = useMemo(() => {
    const map = new Map();
    products.forEach((p) => {
      if (!p.storeId) return;
      if (!map.has(p.storeId)) map.set(p.storeId, []);
      map.get(p.storeId).push(p);
    });
    return map;
  }, [products]);

  const filteredStores = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return stores;
    return stores.filter(
      (s) =>
        s.storeName.toLowerCase().includes(q) ||
        s.storeCodeOnPlatform.toLowerCase().includes(q)
    );
  }, [stores, search]);

  return (
    <div style={{ padding: 24, maxWidth: 1200, margin: '0 auto' }}>
      <div style={{ marginBottom: 16 }}>
        <Link to="/products" style={{ display: 'inline-flex', alignItems: 'center', gap: 6, color: '#4f46e5', textDecoration: 'none', fontSize: 13, fontWeight: 600 }}>
          <ArrowLeft size={15} /> Quay lại Quản lý Sản phẩm
        </Link>
      </div>

      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12, marginBottom: 20 }}>
        <div>
          <h1 style={{ fontSize: 21, fontWeight: 700, margin: 0, color: '#0f172a' }}>
            {meta.icon} Gian hàng trên {meta.name}
          </h1>
          <p style={{ fontSize: 13, color: '#64748b', margin: '4px 0 0' }}>
            {stores.length} gian hàng · {products.length} sản phẩm — Nhấn vào gian hàng để xem sản phẩm
          </p>
        </div>

        <div style={{ position: 'relative', minWidth: 260 }}>
          <Search size={15} style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', color: '#94a3b8' }} />
          <input
            type="text"
            placeholder="Tìm theo tên gian hàng..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            style={{ width: '100%', padding: '8px 12px 8px 32px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
          />
        </div>
      </div>

      {loading ? (
        <div style={{ padding: 40, textAlign: 'center', color: '#64748b' }}>Đang tải danh sách gian hàng...</div>
      ) : filteredStores.length === 0 ? (
        <div style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: '44px 24px', textAlign: 'center' }}>
          <Store size={38} style={{ color: '#94a3b8', marginBottom: 10 }} />
          <h3 style={{ margin: '0 0 8px', fontSize: 16, color: '#0f172a' }}>Chưa có gian hàng nào trên sàn này</h3>
          <p style={{ margin: '0 auto 18px', maxWidth: 420, fontSize: 13, color: '#64748b' }}>
            Hãy kết nối gian hàng thuộc {meta.name} hoặc khởi tạo bộ dữ liệu mẫu để đồng bộ sản phẩm thật.
          </p>
          <div style={{ display: 'inline-flex', gap: 10 }}>
            <button type="button" onClick={handleSeed} disabled={seeding} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '8px 16px', borderRadius: 8, border: '1px solid #cbd5e1', background: '#fff', fontWeight: 600, fontSize: 13, cursor: 'pointer' }}>
              <Database size={14} /> {seeding ? 'Đang tạo...' : 'Khởi tạo dữ liệu mẫu'}
            </button>
            <Link to="/connect" style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '8px 16px', borderRadius: 8, background: '#4f46e5', color: '#fff', textDecoration: 'none', fontWeight: 600, fontSize: 13 }}>
              <Store size={14} /> Kết nối Gian hàng
            </Link>
          </div>
        </div>
      ) : (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(330px, 1fr))', gap: 16 }}>
          {filteredStores.map((st) => {
            const shopProducts = productsByStore.get(st.id) || [];
            const previewProducts = shopProducts.slice(0, 4);
            const rated = shopProducts.filter((p) => p.averageRating > 0);
            const avgRating = rated.length > 0 ? rated.reduce((s, p) => s + p.averageRating, 0) / rated.length : 0;

            return (
              <div
                key={st.id}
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
                }}
              >
                <div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 10, marginBottom: 10 }}>
                    <div style={{ width: 38, height: 38, borderRadius: 10, background: meta.bg, color: meta.color, display: 'grid', placeItems: 'center', flexShrink: 0 }}>
                      <Store size={18} />
                    </div>
                    <div style={{ minWidth: 0 }}>
                      <h3 style={{ fontSize: 15.5, fontWeight: 700, color: '#0f172a', margin: 0 }}>{st.storeName}</h3>
                      <div style={{ fontSize: 11.5, color: '#94a3b8', fontFamily: 'monospace' }}>{st.storeCodeOnPlatform}</div>
                    </div>
                  </div>
                  {previewProducts.length > 0 && (
                    <div style={{ display: 'flex', gap: 8 }}>
                      {previewProducts.map((p) => (
                        <ProductThumbnail key={p.id} src={p.imageUrl} alt={p.name} width={64} height={64} borderRadius={8} />
                      ))}
                    </div>
                  )}
                </div>

                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', fontSize: 12.5, borderTop: '1px solid #f1f5f9', paddingTop: 12 }}>
                  <div style={{ display: 'flex', gap: 12, color: '#475569' }}>
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4, fontWeight: 600 }}>
                      <Package size={14} color="#4f46e5" /> {st.productCount || shopProducts.length} SP
                    </span>
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                      <MessageSquare size={14} color="#64748b" /> {st.reviewCount}
                    </span>
                    {avgRating > 0 && (
                      <span style={{ display: 'inline-flex', alignItems: 'center', gap: 3, color: '#d97706', fontWeight: 600 }}>
                        <Star size={13} fill="#d97706" /> {avgRating.toFixed(1)}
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
  );
}
