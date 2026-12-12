import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, Package, Search, Star, Store, Database } from 'lucide-react';
import storeService from '../services/storeService';
import productService from '../services/productService';
import './PlatformProductsPage.css';

function normalizeCode(code) {
  return String(code || '').toUpperCase().replace(/-/g, '_');
}

const PLATFORM_LABELS = {
  SHOPEE: { name: 'Shopee Việt Nam', icon: '🛒' },
  LAZADA: { name: 'Lazada Việt Nam', icon: '🏪' },
  TIKTOK_SHOP: { name: 'TikTok Shop Việt Nam', icon: '🎵' },
  TIKI: { name: 'Tiki Việt Nam', icon: '📘' },
};

export default function PlatformProductsPage() {
  const { platformCode: routePlatformCode } = useParams();
  const navigate = useNavigate();
  const targetCode = normalizeCode(routePlatformCode);
  const meta = PLATFORM_LABELS[targetCode] || { name: routePlatformCode || 'Sàn TMĐT', icon: '🏬' };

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
        platformCode: normalizeCode(s.platformCode ?? s.platform_code),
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
    setSeeding(true);
    try {
      await storeService.seedSampleCatalog({ productCount: 5, reviewsPerProduct: 20, publishEvents: true });
      await loadPlatformData();
    } finally {
      setSeeding(false);
    }
  }

  const filteredProducts = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return products;
    return products.filter(
      (p) =>
        p.name.toLowerCase().includes(q) ||
        p.sku.toLowerCase().includes(q) ||
        p.storeName.toLowerCase().includes(q) ||
        p.categoryName.toLowerCase().includes(q)
    );
  }, [products, search]);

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
            {meta.icon} Sản phẩm trên {meta.name}
          </h1>
          <p style={{ fontSize: 13, color: '#64748b', margin: '4px 0 0' }}>
            {stores.length} gian hàng · {products.length} sản phẩm đồng bộ từ SQL Server
          </p>
        </div>

        <div style={{ position: 'relative', minWidth: 260 }}>
          <Search size={15} style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', color: '#94a3b8' }} />
          <input
            type="text"
            placeholder="Tìm sản phẩm, SKU, gian hàng..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            style={{ width: '100%', padding: '8px 12px 8px 32px', borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 13 }}
          />
        </div>
      </div>

      {loading ? (
        <div style={{ padding: 40, textAlign: 'center', color: '#64748b' }}>Đang tải sản phẩm...</div>
      ) : filteredProducts.length === 0 ? (
        <div style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: '44px 24px', textAlign: 'center' }}>
          <Package size={38} style={{ color: '#94a3b8', marginBottom: 10 }} />
          <h3 style={{ margin: '0 0 8px', fontSize: 16, color: '#0f172a' }}>Chưa có sản phẩm nào trên sàn này</h3>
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
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 14 }}>
          {filteredProducts.map((p) => (
            <div
              key={p.id}
              onClick={() => navigate(`/products/${routePlatformCode}/${p.id}`)}
              style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: 16, cursor: 'pointer' }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 11, marginBottom: 8 }}>
                <span style={{ padding: '2px 8px', borderRadius: 999, background: '#f1f5f9', color: '#334155', fontWeight: 600 }}>{p.categoryName}</span>
                <span style={{ color: '#94a3b8', fontFamily: 'monospace' }}>{p.sku}</span>
              </div>
              <h3 style={{ fontSize: 14.5, fontWeight: 600, color: '#0f172a', margin: '0 0 10px' }}>{p.name}</h3>
              <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12, color: '#64748b', borderTop: '1px solid #f1f5f9', paddingTop: 10 }}>
                <span>{p.storeName}</span>
                <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4, color: '#d97706', fontWeight: 600 }}>
                  <Star size={13} fill="#d97706" /> {p.averageRating.toFixed(1)} ({p.reviewCount})
                </span>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
