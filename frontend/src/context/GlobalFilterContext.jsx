import { createContext, useContext, useEffect, useMemo, useState } from 'react';

export const TOPBAR_PLATFORMS = [
  { name: 'Shopee', code: 'SHOPEE', tone: 'shopee' },
  { name: 'Lazada', code: 'LAZADA', tone: 'lazada' },
  { name: 'TikTok Shop', code: 'TIKTOK_SHOP', tone: 'tiktok' },
  { name: 'Tiki', code: 'TIKI', tone: 'tiki' },
];

const ALL_PLATFORM_NAMES = TOPBAR_PLATFORMS.map((p) => p.name);
const NAME_TO_CODE = Object.fromEntries(TOPBAR_PLATFORMS.map((p) => [p.name, p.code]));
const VALID_PERIODS = new Set(['7', '30', '90']);
const STORAGE_KEY = 'absa_global_filter_v1';

function readStoredFilter() {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw);
    const platforms = Array.isArray(parsed?.activePlatforms)
      ? parsed.activePlatforms.filter((name) => NAME_TO_CODE[name])
      : [];
    return {
      activePlatforms: platforms.length > 0 ? platforms : ALL_PLATFORM_NAMES,
      period: VALID_PERIODS.has(String(parsed?.period)) ? String(parsed.period) : '7',
    };
  } catch {
    return null;
  }
}

const GlobalFilterContext = createContext({
  activePlatforms: ALL_PLATFORM_NAMES,
  activePlatformCodes: new Set(TOPBAR_PLATFORMS.map((p) => p.code)),
  togglePlatform: () => {},
  period: '7',
  setPeriod: () => {},
  isWithinPeriod: () => true,
});

export function GlobalFilterProvider({ children }) {
  const [activePlatforms, setActivePlatforms] = useState(
    () => readStoredFilter()?.activePlatforms ?? ALL_PLATFORM_NAMES
  );
  const [period, setPeriod] = useState(
    () => readStoredFilter()?.period ?? '7'
  );

  useEffect(() => {
    try {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ activePlatforms, period }));
    } catch {
      // Ignore storage quota/privacy-mode errors
    }
  }, [activePlatforms, period]);

  const togglePlatform = (platform) => {
    setActivePlatforms((current) =>
      current.includes(platform)
        ? current.filter((item) => item !== platform)
        : [...current, platform]
    );
  };

  const activePlatformCodes = useMemo(
    () => new Set(activePlatforms.map((name) => NAME_TO_CODE[name]).filter(Boolean)),
    [activePlatforms]
  );

  const isWithinPeriod = useMemo(() => {
    const days = Number(period);
    if (!Number.isFinite(days) || days <= 0) return () => true;
    const cutoff = Date.now() - days * 86400000;
    return (dateValue) => {
      if (!dateValue) return true;
      const ts = new Date(dateValue).getTime();
      return Number.isNaN(ts) || ts >= cutoff;
    };
  }, [period]);

  return (
    <GlobalFilterContext.Provider
      value={{
        activePlatforms,
        activePlatformCodes,
        togglePlatform,
        period,
        setPeriod,
        isWithinPeriod,
      }}
    >
      {children}
    </GlobalFilterContext.Provider>
  );
}

export function useGlobalFilter() {
  return useContext(GlobalFilterContext);
}
