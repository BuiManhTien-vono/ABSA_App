import { useMemo } from 'react';
import { Store } from 'lucide-react';
import './PlatformStoreFilter.css';

const PLATFORM_STYLE = {
  SHOPEE: { shortName: 'Shopee', icon: '🛒', color: '#ee4d2d' },
  LAZADA: { shortName: 'Lazada', icon: '🏪', color: '#1d4ed8' },
  TIKI: { shortName: 'Tiki', icon: '📘', color: '#0284c7' },
  TIKTOK_SHOP: { shortName: 'TikTok Shop', icon: '🎵', color: '#111827' },
};

function getPlatformMeta(code, fallbackName = 'Sàn TMĐT') {
  const key = String(code || '').toUpperCase();
  return PLATFORM_STYLE[key] || { shortName: key || fallbackName, icon: '🏬', color: '#4f46e5' };
}

export function normalizePlatformStore(s) {
  const code = String(s.platformCode ?? s.platform_code ?? '').toUpperCase();
  return {
    id: s.id,
    storeName: s.storeName ?? s.store_name ?? 'Gian hàng',
    platformCode: code,
    platformName: s.platformName ?? s.platform_name ?? getPlatformMeta(code).shortName,
  };
}

export function PlatformBadge({ code, name }) {
  if (!code && !name) return null;
  const meta = getPlatformMeta(code, name);
  return (
    <span
      className="ps-platform-badge"
      style={{ background: meta.color }}
      title={meta.shortName}
    >
      {meta.shortName}
    </span>
  );
}

export default function PlatformStoreFilter({
  stores = [],
  selectedPlatform = 'ALL',
  selectedStoreId = '',
  onPlatformChange,
  onStoreChange,
  showGlobalOption = false,
  label = 'Lọc theo Sàn TMĐT và Gian hàng',
}) {
  const normalizedStores = useMemo(
    () => stores.map(normalizePlatformStore),
    [stores]
  );

  const platformGroups = useMemo(() => {
    const map = new Map();
    normalizedStores.forEach((st) => {
      const code = st.platformCode || 'OTHER';
      if (!map.has(code)) {
        map.set(code, { code, ...getPlatformMeta(code, st.platformName), stores: [] });
      }
      map.get(code).stores.push(st);
    });
    return Array.from(map.values());
  }, [normalizedStores]);

  const visibleStores = useMemo(() => {
    if (selectedPlatform === 'ALL') return normalizedStores;
    return normalizedStores.filter((st) => (st.platformCode || 'OTHER') === selectedPlatform);
  }, [normalizedStores, selectedPlatform]);

  if (normalizedStores.length === 0) return null;

  return (
    <div className="ps-filter" aria-label={label}>
      {/* Tầng 1: Chọn Sàn TMĐT */}
      <div className="ps-filter__platforms" role="tablist" aria-label="Chọn Sàn TMĐT">
        <button
          type="button"
          role="tab"
          aria-selected={selectedPlatform === 'ALL'}
          className={`ps-filter__platform-tab ${selectedPlatform === 'ALL' ? 'active' : ''}`}
          style={selectedPlatform === 'ALL' ? { background: '#4f46e5', borderColor: '#4f46e5', color: '#fff' } : undefined}
          onClick={() => {
            onPlatformChange('ALL');
            onStoreChange('');
          }}
        >
          Tất cả sàn
          <span className="ps-filter__count">{normalizedStores.length}</span>
        </button>

        {platformGroups.map((grp) => {
          const active = selectedPlatform === grp.code;
          return (
            <button
              key={grp.code}
              type="button"
              role="tab"
              aria-selected={active}
              className={`ps-filter__platform-tab ${active ? 'active' : ''}`}
              style={active ? { background: grp.color, borderColor: grp.color, color: '#fff' } : undefined}
              onClick={() => {
                onPlatformChange(grp.code);
                if (selectedStoreId && !grp.stores.some((s) => s.id === selectedStoreId)) {
                  onStoreChange('');
                }
              }}
            >
              <span>{grp.icon} {grp.shortName}</span>
              <span className="ps-filter__count">{grp.stores.length}</span>
            </button>
          );
        })}
      </div>

      {/* Tầng 2: Chọn Shop thuộc Sàn */}
      <div className="ps-filter__shops" role="group" aria-label="Chọn Gian hàng">
        <span className="ps-filter__shops-label">
          <Store size={13} />
          Shop:
        </span>
        <button
          type="button"
          className={`ps-filter__shop-pill ${!selectedStoreId ? 'active' : ''}`}
          onClick={() => onStoreChange('')}
        >
          Tất cả ({visibleStores.length})
        </button>
        {showGlobalOption && (
          <button
            type="button"
            className={`ps-filter__shop-pill ${selectedStoreId === 'GLOBAL' ? 'active' : ''}`}
            onClick={() => {
              onPlatformChange('ALL');
              onStoreChange('GLOBAL');
            }}
          >
            🌐 Toàn hệ thống
          </button>
        )}
        {visibleStores.map((st) => {
          const active = selectedStoreId === st.id;
          const pMeta = getPlatformMeta(st.platformCode, st.platformName);
          return (
            <button
              key={st.id}
              type="button"
              className={`ps-filter__shop-pill ${active ? 'active' : ''}`}
              onClick={() => onStoreChange(st.id)}
            >
              {selectedPlatform === 'ALL' && <span>{pMeta.icon}</span>}
              <span>{st.storeName}</span>
            </button>
          );
        })}
      </div>
    </div>
  );
}
