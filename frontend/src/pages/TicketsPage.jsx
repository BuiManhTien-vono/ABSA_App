import { useContext, useState, useMemo } from 'react';
import {
  Headset, CheckCircle2, Clock, LayoutGrid, Table2, X, Store, ArrowLeft, ChevronRight,
  CircleAlert, Sparkles, Database, AlertCircle, MessageSquare, Send
} from 'lucide-react';
import ticketService from '../services/ticketService';
import storeService from '../services/storeService';
import userService from '../services/userService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import { useGlobalFilter } from '../context/GlobalFilterContext';
import { AuthContext } from '../context/auth';
import './TicketsPage.css';

const PLATFORM_STYLE = {
  SHOPEE: { name: 'Shopee Việt Nam', shortName: 'Shopee', icon: '🛒', color: '#ee4d2d', bg: '#fff1ed' },
  LAZADA: { name: 'Lazada Việt Nam', shortName: 'Lazada', icon: '🏪', color: '#1d4ed8', bg: '#eff6ff' },
  TIKI: { name: 'Tiki Việt Nam', shortName: 'Tiki', icon: '📘', color: '#0284c7', bg: '#e0f2fe' },
  TIKTOK_SHOP: { name: 'TikTok Shop Việt Nam', shortName: 'TikTok Shop', icon: '🎵', color: '#111827', bg: '#f1f5f9' },
};

const PRIORITY_BADGE = {
  URGENT: 'badge--urgent',
  HIGH: 'badge--high',
  MEDIUM: 'badge--medium',
  LOW: 'badge--low',
};

const STATUS_BADGE = {
  OPEN: 'badge--open',
  IN_PROGRESS: 'badge--in-progress',
  RESOLVED: 'badge--resolved',
  CLOSED: 'badge--closed',
};

const KANBAN_COLUMNS = [
  { key: 'OPEN', label: 'Đang mở', cls: 'kanban-column--open', icon: CircleAlert },
  { key: 'IN_PROGRESS', label: 'Đang xử lý', cls: 'kanban-column--progress', icon: Clock },
  { key: 'RESOLVED', label: 'Đã giải quyết', cls: 'kanban-column--resolved', icon: CheckCircle2 },
  { key: 'CLOSED', label: 'Đã đóng', cls: 'kanban-column--closed', icon: CheckCircle2 },
];

function getInitial(name) {
  return (name || 'U').charAt(0).toUpperCase();
}

function getPlatformMeta(code, fallbackName = 'Sàn TMĐT') {
  const key = String(code || '').toUpperCase();
  return PLATFORM_STYLE[key] || {
    name: fallbackName,
    shortName: key || fallbackName,
    icon: '🏬',
    color: '#4f46e5',
    bg: '#eef2ff',
  };
}

function normalizeStore(s) {
  const code = String(s.platformCode ?? s.platform_code ?? '').toUpperCase();
  return {
    id: s.id,
    storeName: s.storeName ?? s.store_name ?? '',
    platformCode: code,
    platformName: s.platformName ?? s.platform_name ?? getPlatformMeta(code).name,
    storeCodeOnPlatform: s.storeCodeOnPlatform ?? s.store_code_on_platform ?? '',
    status: String(s.status ?? 'CONNECTED').toUpperCase(),
  };
}

function mapStoreStat(s) {
  return {
    storeId: s.storeId ?? s.store_id ?? '',
    storeName: s.storeName ?? s.store_name ?? '',
    platformCode: String(s.platformCode ?? s.platform_code ?? '').toUpperCase(),
    totalCount: s.totalCount ?? s.total_count ?? 0,
    openCount: s.openCount ?? s.open_count ?? 0,
    inProgressCount: s.inProgressCount ?? s.in_progress_count ?? 0,
    resolvedCount: s.resolvedCount ?? s.resolved_count ?? 0,
    closedCount: s.closedCount ?? s.closed_count ?? 0,
    urgentCount: s.urgentCount ?? s.urgent_count ?? 0,
    slaBreachedCount: s.slaBreachedCount ?? s.sla_breached_count ?? 0,
  };
}

function mapTicketDto(t) {
  return {
    ...t,
    storeId: t.storeId ?? t.store_id ?? '',
    platformCode: String(t.platformCode ?? t.platform_code ?? '').toUpperCase(),
    customerName: t.customerName ?? t.customer_name ?? '',
    reviewId: t.reviewId ?? t.review_id ?? null,
    reviewRating: t.reviewRating ?? t.review_rating ?? 0,
    reviewComment: t.reviewComment ?? t.review_comment ?? '',
    productName: t.productName ?? t.product_name ?? '',
    storeName: t.storeName ?? t.store_name ?? '',
    assignedToId: t.assignedToUserId ?? t.assigned_to_user_id ?? t.assignedToId ?? t.assigned_to_id ?? null,
    assignedToName: t.assignedToUserName ?? t.assigned_to_user_name ?? t.assignedToName ?? t.assigned_to_name ?? '',
    createdAt: t.createdAt ?? t.created_at ?? null,
    resolvedAt: t.resolvedAt ?? t.resolved_at ?? null,
    resolutionNotes: t.resolutionNotes ?? t.resolution_notes ?? '',
    dueAt: t.dueAt ?? t.due_at ?? null,
    isSlaBreached: Boolean(t.isSlaBreached ?? t.is_sla_breached),
    escalatedAt: t.escalatedAt ?? t.escalated_at ?? null,
    aiAnalysis: t.aiAnalysis ?? t.ai_analysis ?? t.customerInsight ?? t.customer_insight ?? '',
  };
}

function formatSlaCountdown(dueAt, isBreached, status) {
  if (status === 'RESOLVED' || status === 'CLOSED') return null;
  if (isBreached) return 'VI PHẠM SLA';
  if (!dueAt) return null;
  const diffMs = new Date(dueAt).getTime() - Date.now();
  if (Number.isNaN(diffMs)) return null;
  if (diffMs <= 0) return 'QUÁ HẠN SLA';
  const totalMins = Math.floor(diffMs / 60000);
  const hrs = Math.floor(totalMins / 60);
  const mins = totalMins % 60;
  return hrs > 0 ? `SLA còn ${hrs}h ${mins}m` : `SLA còn ${mins}m`;
}

export default function TicketsPage() {
  const queryClient = useAppQueryClient();
  const user = useContext(AuthContext)?.user ?? null;
  const { activePlatformCodes, isWithinPeriod } = useGlobalFilter();
  const [seeding, setSeeding] = useState(false);
  const [mutationError, setMutationError] = useState('');
  const [selectedPlatform, setSelectedPlatform] = useState('ALL');
  const [selectedStoreId, setSelectedStoreId] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [assigneeFilter, setAssigneeFilter] = useState('ALL'); // 'ALL' | 'MINE' | 'UNASSIGNED'
  const [selectedTicket, setSelectedTicket] = useState(null);
  const [assigningTicket, setAssigningTicket] = useState(false);

  const usersQuery = useAppQuery({
    queryKey: ['ticket-assignable-users'],
    queryFn: async () => {
      try {
        const res = await userService.getUsers({ pageSize: 100 });
        return Array.isArray(res) ? res : (res?.items ?? []);
      } catch {
        return [];
      }
    },
  });
  const assignableUsers = usersQuery.data ?? [];
  const [resolutionNotes, setResolutionNotes] = useState('');
  const [draftStatus, setDraftStatus] = useState('OPEN');
  const [savingTicket, setSavingTicket] = useState(false);
  const [comments, setComments] = useState([]);
  const [commentText, setCommentText] = useState('');
  const [postingComment, setPostingComment] = useState(false);
  const [viewMode, setViewMode] = useState('kanban'); // 'kanban' | 'table'

  const activePlatformParam = !selectedStoreId && selectedPlatform !== 'ALL' ? selectedPlatform : undefined;

  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 100 }).catch(() => ({ items: [] })),
  });

  const ticketsQuery = useAppQuery({
    queryKey: ['tickets', statusFilter || '', selectedStoreId || '', activePlatformParam || ''],
    queryFn: () => ticketService.getTickets({
      pageSize: 100,
      status: statusFilter || undefined,
      storeId: selectedStoreId || undefined,
      platformCode: activePlatformParam,
    }),
  });

  const statsQuery = useAppQuery({
    queryKey: ['ticket-stats', selectedStoreId || '', activePlatformParam || ''],
    queryFn: () => ticketService.getStats({
      storeId: selectedStoreId || undefined,
      platformCode: activePlatformParam,
    }).catch(() => null),
  });

  const stores = useMemo(
    () => (Array.isArray(storesQuery.data?.items) ? storesQuery.data.items.map(normalizeStore) : [])
      .filter((s) => !s.platformCode || activePlatformCodes.has(s.platformCode)),
    [storesQuery.data, activePlatformCodes]
  );

  const tickets = useMemo(
    () => (Array.isArray(ticketsQuery.data?.items) ? ticketsQuery.data.items.map(mapTicketDto) : [])
      .filter((t) => (!t.platformCode || activePlatformCodes.has(t.platformCode)) && isWithinPeriod(t.createdAt)),
    [ticketsQuery.data, activePlatformCodes, isWithinPeriod]
  );

  const serverStats = statsQuery.data ?? null;
  const loading = ticketsQuery.isLoading;
  const errorMessage = mutationError
    || (ticketsQuery.error ? (ticketsQuery.error?.message || 'Không thể tải danh sách Ticket từ máy chủ.') : '');

  // Map per-store stats from server ByStore (fallback to client ticket aggregation if server didn't send ByStore)
  const storeStatsById = useMemo(() => {
    const map = new Map();
    const rawByStore = serverStats?.by_store ?? serverStats?.byStore ?? [];
    if (Array.isArray(rawByStore) && rawByStore.length > 0) {
      rawByStore.map(mapStoreStat).forEach((st) => {
        if (st.storeId) map.set(st.storeId, st);
      });
      return map;
    }
    tickets.forEach((t) => {
      if (!t.storeId) return;
      if (!map.has(t.storeId)) {
        map.set(t.storeId, {
          storeId: t.storeId,
          storeName: t.storeName,
          platformCode: t.platformCode,
          totalCount: 0,
          openCount: 0,
          inProgressCount: 0,
          resolvedCount: 0,
          closedCount: 0,
          urgentCount: 0,
          slaBreachedCount: 0,
        });
      }
      const entry = map.get(t.storeId);
      entry.totalCount += 1;
      if (t.status === 'OPEN') entry.openCount += 1;
      if (t.status === 'IN_PROGRESS') entry.inProgressCount += 1;
      if (t.status === 'RESOLVED') entry.resolvedCount += 1;
      if (t.status === 'CLOSED') entry.closedCount += 1;
      if ((t.priority === 'URGENT' || t.priority === 'HIGH') && t.status !== 'RESOLVED' && t.status !== 'CLOSED') entry.urgentCount += 1;
      if (t.isSlaBreached) entry.slaBreachedCount += 1;
    });
    return map;
  }, [serverStats, tickets]);

  // Group stores by platform for the Platform Tabs bar
  const platformGroups = useMemo(() => {
    const map = new Map();
    stores.forEach((st) => {
      const code = st.platformCode || 'OTHER';
      if (!map.has(code)) {
        map.set(code, { code, ...getPlatformMeta(code, st.platformName), stores: [], ticketCount: 0, openCount: 0 });
      }
      const grp = map.get(code);
      const stStat = storeStatsById.get(st.id);
      grp.stores.push(st);
      grp.ticketCount += stStat?.totalCount ?? 0;
      grp.openCount += stStat?.openCount ?? 0;
    });
    return Array.from(map.values());
  }, [stores, storeStatsById]);

  const visibleStores = useMemo(() => {
    const filtered = selectedPlatform === 'ALL'
      ? stores
      : stores.filter((st) => st.platformCode === selectedPlatform);
    return [...filtered].sort((a, b) => {
      const aOpen = storeStatsById.get(a.id)?.openCount ?? 0;
      const bOpen = storeStatsById.get(b.id)?.openCount ?? 0;
      if (bOpen !== aOpen) return bOpen - aOpen;
      return (storeStatsById.get(b.id)?.totalCount ?? 0) - (storeStatsById.get(a.id)?.totalCount ?? 0);
    });
  }, [stores, selectedPlatform, storeStatsById]);

  const selectedStore = useMemo(
    () => stores.find((s) => s.id === selectedStoreId) || null,
    [stores, selectedStoreId]
  );

  const totalAllStoresTickets = useMemo(
    () => platformGroups.reduce((sum, g) => sum + g.ticketCount, 0),
    [platformGroups]
  );

  async function loadData() {
    setMutationError('');
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['tickets'] }),
      queryClient.invalidateQueries({ queryKey: ['ticket-stats'] }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ]);
  }

  async function handleSeedSampleCatalog() {
    try {
      setSeeding(true);
      setMutationError('');
      await storeService.seedSampleCatalog({ productCount: 5, reviewsPerProduct: 20, publishEvents: true });
      await loadData();
    } catch (err) {
      setMutationError('Khởi tạo dữ liệu mẫu thất bại: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setSeeding(false);
    }
  }

  function handleSelectPlatform(code) {
    setSelectedPlatform(code);
    setSelectedStoreId('');
  }

  function handleSelectStore(store) {
    setSelectedStoreId(store.id);
    if (store.platformCode) {
      setSelectedPlatform(store.platformCode);
    }
  }

  async function openTicketDetail(ticket) {
    setSelectedTicket(ticket);
    setDraftStatus(ticket.status || 'OPEN');
    setResolutionNotes(ticket.resolutionNotes || '');
    setComments([]);
    try {
      const [detail, commentList] = await Promise.all([
        ticketService.getTicketById(ticket.id).catch(() => null),
        ticketService.getComments ? ticketService.getComments(ticket.id).catch(() => []) : Promise.resolve([]),
      ]);
      if (detail) {
        const mapped = mapTicketDto(detail);
        setSelectedTicket((prev) => (prev && prev.id === ticket.id ? { ...prev, ...mapped } : prev));
        if (mapped.status) setDraftStatus(mapped.status);
        if (mapped.resolutionNotes) {
          setResolutionNotes(mapped.resolutionNotes);
        }
      }
      if (Array.isArray(commentList)) setComments(commentList);
    } catch {
      // Keep list item details when offline
    }
  }

  async function handleAddComment(e) {
    e.preventDefault();
    if (!selectedTicket || !commentText.trim() || !ticketService.addComment) return;
    try {
      setPostingComment(true);
      const created = await ticketService.addComment(selectedTicket.id, {
        content: commentText.trim(),
        is_internal: true,
      });
      if (created) setComments((prev) => [...prev, created]);
      setCommentText('');
    } catch (err) {
      alert('Không thể gửi bình luận: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setPostingComment(false);
    }
  }

  async function handleSaveTicket(e) {
    e.preventDefault();
    if (!selectedTicket) return;
    setSavingTicket(true);
    try {
      const trimmedNotes = resolutionNotes.trim();
      if (draftStatus === 'RESOLVED') {
        await ticketService.resolveTicket(selectedTicket.id, trimmedNotes);
      } else if (draftStatus !== selectedTicket.status) {
        await ticketService.updateStatus(selectedTicket.id, draftStatus);
      }
      await loadData();
      setSelectedTicket(null);
      setResolutionNotes('');
    } catch (err) {
      alert('Lỗi: ' + (err?.message || 'Không thể lưu thay đổi ticket'));
    } finally {
      setSavingTicket(false);
    }
  }

  async function handleStatusChange(ticketId, newStatus, e) {
    if (e) e.stopPropagation();
    try {
      await ticketService.updateStatus(ticketId, newStatus);
      await loadData();
      if (selectedTicket?.id === ticketId) {
        setSelectedTicket((prev) => (prev ? { ...prev, status: newStatus } : null));
      }
    } catch (err) {
      console.error(err);
      alert('Không thể cập nhật trạng thái: ' + (err?.message || 'Lỗi máy chủ'));
    }
  }

  async function handleAssignTicket(ticketId, userIdValue) {
    const userId = userIdValue ? String(userIdValue).trim() : '';
    if (!userId) return;
    const matchedUser = assignableUsers.find((u) => String(u.id) === userId);
    const assignedName = matchedUser ? (matchedUser.fullName ?? matchedUser.full_name ?? matchedUser.username ?? '') : '';

    setAssigningTicket(true);
    try {
      await ticketService.assignTicket(ticketId, userId);
      setSelectedTicket((prev) => (
        prev && prev.id === ticketId
          ? { ...prev, assignedToId: userId, assignedToName: assignedName }
          : prev
      ));
      await loadData();
    } catch (err) {
      console.error(err);
      alert('Không thể phân công nhân viên: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setAssigningTicket(false);
    }
  }

  // Filter tickets client-side too (for unit tests where mock returns full list)
  const scopedTickets = useMemo(() => {
    return tickets.filter((t) => {
      if (selectedStoreId && t.storeId && t.storeId !== selectedStoreId) return false;
      if (!selectedStoreId && selectedPlatform !== 'ALL' && t.platformCode && t.platformCode !== selectedPlatform) return false;
      return true;
    });
  }, [tickets, selectedStoreId, selectedPlatform]);

  const openCount = serverStats?.open_count ?? serverStats?.openCount ?? scopedTickets.filter((t) => t.status === 'OPEN').length;
  const inProgressCount = serverStats?.in_progress_count ?? serverStats?.inProgressCount ?? scopedTickets.filter((t) => t.status === 'IN_PROGRESS').length;
  const resolvedCount = serverStats?.resolved_count ?? serverStats?.resolvedCount ?? scopedTickets.filter((t) => t.status === 'RESOLVED').length;
  const urgentCount = serverStats?.urgent_count ?? serverStats?.urgentCount ?? scopedTickets.filter((t) => t.priority === 'URGENT' || t.priority === 'HIGH').length;
  const slaBreachedCount = serverStats?.sla_breached_count ?? serverStats?.slaBreachedCount ?? scopedTickets.filter((t) => t.isSlaBreached).length;

  const statCards = [
    { key: 'open', label: 'Ticket Đang Mở', value: openCount, cls: 'ticket-stat-card--open' },
    { key: 'progress', label: 'Đang Xử Lý', value: inProgressCount, cls: 'ticket-stat-card--progress' },
    { key: 'resolved', label: 'Đã Giải Quyết', value: resolvedCount, cls: 'ticket-stat-card--resolved' },
    { key: 'urgent', label: 'Ưu Tiên Gấp', value: urgentCount, cls: 'ticket-stat-card--urgent' },
    { key: 'sla', label: 'Vi Phạm SLA', value: slaBreachedCount, cls: 'ticket-stat-card--urgent' },
  ];

  const currentUserId = String(user?.id ?? user?.userId ?? user?.user_id ?? '').trim().toLowerCase();
  const currentUserName = String(user?.fullName ?? user?.full_name ?? user?.email ?? '').trim().toLowerCase();
  const isAssignedToMe = (t) => {
    const tid = String(t.assignedToId ?? '').trim().toLowerCase();
    if (currentUserId && tid) return tid === currentUserId;
    const tname = String(t.assignedToName ?? '').trim().toLowerCase();
    return Boolean(currentUserName && tname && tname === currentUserName);
  };

  const mineCount = useMemo(
    () => scopedTickets.filter(isAssignedToMe).length,
    [scopedTickets, currentUserId, currentUserName]
  );
  const unassignedCount = useMemo(
    () => scopedTickets.filter((t) => !t.assignedToId && !t.assignedToName).length,
    [scopedTickets]
  );

  const assigneeScopedTickets = useMemo(() => {
    if (assigneeFilter === 'MINE') {
      return scopedTickets.filter(isAssignedToMe);
    }
    if (assigneeFilter === 'UNASSIGNED') {
      return scopedTickets.filter((t) => !t.assignedToId && !t.assignedToName);
    }
    return scopedTickets;
  }, [scopedTickets, assigneeFilter, currentUserId, currentUserName]);

  const filteredTickets = statusFilter ? assigneeScopedTickets.filter((t) => t.status === statusFilter) : assigneeScopedTickets;

  const groupedTickets = {};
  KANBAN_COLUMNS.forEach((col) => { groupedTickets[col.key] = []; });
  filteredTickets.forEach((t) => {
    if (groupedTickets[t.status]) groupedTickets[t.status].push(t);
    else if (groupedTickets.OPEN) groupedTickets.OPEN.push(t);
  });

  const selectedStorePlatform = selectedStore ? getPlatformMeta(selectedStore.platformCode, selectedStore.platformName) : null;

  return (
    <div className="tickets-page">
      {/* Header */}
      <div className="tickets-page__header" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: 12 }}>
        <div>
          <h1 className="tickets-page__title">
            <Headset size={22} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8 }} />
            Hệ thống Ticket CSKH & Khiếu Nại theo Sàn / Gian hàng
          </h1>
          <p className="tickets-page__subtitle">
            Phân loại ticket tự động theo từng sàn TMĐT và từng gian hàng · Theo dõi SLA & xử lý khiếu nại tập trung
          </p>
        </div>
        {tickets.length === 0 && stores.length === 0 && !loading && (
          <button type="button" className="btn btn--secondary btn--sm" onClick={handleSeedSampleCatalog} disabled={seeding}>
            <Database size={14} /> {seeding ? 'Đang khởi tạo...' : 'Khởi tạo dữ liệu mẫu'}
          </button>
        )}
      </div>

      {errorMessage && (
        <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, padding: '10px 14px', marginBottom: 16, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {errorMessage}
          </span>
          <button type="button" onClick={loadData} style={{ padding: '5px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}>
            Thử lại
          </button>
        </div>
      )}

      {/* Platform Filter Tabs (Tầng 1: Theo từng Sàn TMĐT) */}
      {platformGroups.length > 0 && (
        <div className="tickets-platform-tabs" role="tablist" aria-label="Lọc Ticket theo Sàn TMĐT">
          <button
            type="button"
            className={`tickets-platform-tab ${selectedPlatform === 'ALL' && !selectedStoreId ? 'active' : ''}`}
            style={selectedPlatform === 'ALL' && !selectedStoreId ? { background: '#4f46e5', borderColor: '#4f46e5', color: '#fff' } : undefined}
            onClick={() => handleSelectPlatform('ALL')}
          >
            Tất cả sàn ({stores.length} shop)
            <span className="tickets-platform-tab__count">{totalAllStoresTickets}</span>
          </button>
          {platformGroups.map((grp) => {
            const active = selectedPlatform === grp.code;
            return (
              <button
                key={grp.code}
                type="button"
                className={`tickets-platform-tab ${active ? 'active' : ''}`}
                style={active ? { background: grp.color, borderColor: grp.color, color: '#fff' } : undefined}
                onClick={() => handleSelectPlatform(grp.code)}
              >
                <span>{grp.icon} {grp.shortName} ({grp.stores.length})</span>
                <span className="tickets-platform-tab__count">{grp.ticketCount}</span>
              </button>
            );
          })}
        </div>
      )}

      {/* Active Shop Drill-down Banner OR Shop Cards Grid (Tầng 2: Theo từng Shop) */}
      {selectedStore ? (
        <div className="tickets-active-shop-bar" data-testid="active-shop-banner">
          <div style={{ display: 'flex', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
            <button
              type="button"
              className="btn btn--secondary btn--sm"
              onClick={() => {
                setSelectedStoreId('');
                setSelectedPlatform('ALL');
              }}
            >
              <ArrowLeft size={14} /> Tất cả gian hàng
            </button>
            <span
              className="tickets-platform-pill"
              style={{ background: selectedStorePlatform.bg, color: selectedStorePlatform.color }}
            >
              {selectedStorePlatform.icon} {selectedStorePlatform.shortName}
            </span>
            <div>
              <div style={{ fontSize: 15, fontWeight: 700, color: '#0f172a' }}>{selectedStore.storeName}</div>
              <div style={{ fontSize: 11.5, color: '#64748b', fontFamily: 'monospace' }}>{selectedStore.storeCodeOnPlatform}</div>
            </div>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <label htmlFor="quick-switch-shop" style={{ fontSize: 12, color: '#64748b', fontWeight: 600 }}>Chuyển nhanh shop:</label>
            <select
              id="quick-switch-shop"
              className="customer-risk-select"
              value={selectedStoreId}
              onChange={(e) => {
                const nextId = e.target.value;
                if (!nextId) {
                  setSelectedStoreId('');
                  return;
                }
                const target = stores.find((s) => s.id === nextId);
                if (target) handleSelectStore(target);
              }}
            >
              <option value="">-- Tất cả gian hàng --</option>
              {visibleStores.map((st) => (
                <option key={st.id} value={st.id}>
                  [{getPlatformMeta(st.platformCode).shortName}] {st.storeName} ({storeStatsById.get(st.id)?.totalCount ?? 0})
                </option>
              ))}
            </select>
          </div>
        </div>
      ) : visibleStores.length > 0 && (
        <div className="tickets-shop-section">
          <div className="tickets-shop-section__header">
            <h2 className="tickets-shop-section__title">
              <Store size={16} color="#4f46e5" />
              Chọn Gian hàng để xử lý Ticket ({visibleStores.length} shop)
            </h2>
            <span style={{ fontSize: 12, color: '#64748b' }}>
              Bấm vào từng shop để lọc riêng Kanban &amp; Bảng khiếu nại của shop đó
            </span>
          </div>

          <div className="tickets-shop-grid">
            {visibleStores.map((st) => {
              const pMeta = getPlatformMeta(st.platformCode, st.platformName);
              const stStat = storeStatsById.get(st.id) || {
                totalCount: 0, openCount: 0, inProgressCount: 0, resolvedCount: 0, urgentCount: 0, slaBreachedCount: 0,
              };
              return (
                <div
                  key={st.id}
                  data-testid={`ticket-shop-card-${st.id}`}
                  className="tickets-shop-card"
                  onClick={() => handleSelectStore(st)}
                >
                  <div className="tickets-shop-card__top">
                    <span className="tickets-platform-pill" style={{ background: pMeta.bg, color: pMeta.color }}>
                      {pMeta.icon} {pMeta.shortName}
                    </span>
                    <span
                      className="tickets-platform-pill"
                      style={{
                        background: stStat.openCount > 0 ? '#fef2f2' : '#f1f5f9',
                        color: stStat.openCount > 0 ? '#dc2626' : '#475569',
                      }}
                    >
                      {stStat.totalCount} ticket
                    </span>
                  </div>

                  <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                    <div style={{ width: 34, height: 34, borderRadius: 9, background: pMeta.bg, color: pMeta.color, display: 'grid', placeItems: 'center', flexShrink: 0 }}>
                      <Store size={16} />
                    </div>
                    <div style={{ minWidth: 0 }}>
                      <h3 className="tickets-shop-card__name">{st.storeName}</h3>
                      <div className="tickets-shop-card__code">{st.storeCodeOnPlatform}</div>
                    </div>
                  </div>

                  <div className="tickets-shop-card__metrics">
                    <div className="tickets-shop-metric">
                      <span className="tickets-shop-metric__val" style={{ color: '#ef4444' }}>{stStat.openCount}</span>
                      <span className="tickets-shop-metric__lbl">Đang mở</span>
                    </div>
                    <div className="tickets-shop-metric">
                      <span className="tickets-shop-metric__val" style={{ color: '#f59e0b' }}>{stStat.inProgressCount}</span>
                      <span className="tickets-shop-metric__lbl">Đang xử lý</span>
                    </div>
                    <div className="tickets-shop-metric">
                      <span className="tickets-shop-metric__val" style={{ color: '#10b981' }}>{stStat.resolvedCount}</span>
                      <span className="tickets-shop-metric__lbl">Đã xong</span>
                    </div>
                  </div>

                  <div className="tickets-shop-card__footer">
                    <span style={{ color: stStat.urgentCount > 0 ? '#7c3aed' : '#64748b', fontWeight: 600 }}>
                      {stStat.urgentCount > 0 ? `🔥 ${stStat.urgentCount} ưu tiên gấp` : 'Ổn định'}
                    </span>
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 2, color: '#4f46e5', fontWeight: 700 }}>
                      Xem ticket <ChevronRight size={14} />
                    </span>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}

      {/* Stats Grid (tự động cập nhật theo Sàn / Shop đang chọn) */}
      <div className="tickets-stats stagger-children">
        {statCards.map((s) => (
          <div key={s.key} className={`ticket-stat-card ${s.cls}`}>
            <span className="ticket-stat__label">{s.label}</span>
            <span className="ticket-stat__value">{s.value}</span>
          </div>
        ))}
      </div>

      {/* Toolbar */}
      <div className="tickets-toolbar">
        <div className="tickets-toolbar__filters">
          {['', 'OPEN', 'IN_PROGRESS', 'RESOLVED', 'CLOSED'].map((f) => {
            const count = f ? assigneeScopedTickets.filter((t) => t.status === f).length : assigneeScopedTickets.length;
            return (
              <button
                key={f || 'all'}
                className={`ticket-filter-chip ${statusFilter === f ? 'active' : ''}`}
                onClick={() => setStatusFilter(f)}
              >
                {f === 'OPEN' ? 'Đang mở' : f === 'IN_PROGRESS' ? 'Đang xử lý' : f === 'RESOLVED' ? 'Đã giải quyết' : f === 'CLOSED' ? 'Đã đóng' : 'Tất cả'} ({count})
              </button>
            );
          })}
          <span style={{ width: 1, height: 20, background: 'var(--surface-200)', margin: '0 2px', alignSelf: 'center' }} aria-hidden="true" />
          <div style={{ display: 'inline-flex', gap: 6, flexShrink: 0 }} role="group" aria-label="Lọc theo người phụ trách">
            {[
              { key: 'ALL', label: 'Mọi người', count: scopedTickets.length },
              { key: 'MINE', label: 'Của tôi', count: mineCount },
              { key: 'UNASSIGNED', label: 'Chưa gán', count: unassignedCount },
            ].map((opt) => (
              <button
                key={opt.key}
                type="button"
                className={`ticket-filter-chip ${assigneeFilter === opt.key ? 'active' : ''}`}
                onClick={() => setAssigneeFilter(opt.key)}
              >
                {opt.label} ({opt.count})
              </button>
            ))}
          </div>
        </div>

        <div className="tickets-view-toggle">
          <button className={viewMode === 'kanban' ? 'active' : ''} onClick={() => setViewMode('kanban')}>
            <LayoutGrid size={13} /> Kanban
          </button>
          <button className={viewMode === 'table' ? 'active' : ''} onClick={() => setViewMode('table')}>
            <Table2 size={13} /> Bảng
          </button>
        </div>
      </div>

      {/* Content */}
      {loading ? (
        <div className="empty-state">Đang tải danh sách ticket CSKH...</div>
      ) : viewMode === 'kanban' ? (
        /* Kanban Board */
        <div className="tickets-kanban">
          {KANBAN_COLUMNS.map((col) => {
            const Icon = col.icon;
            const items = groupedTickets[col.key] || [];
            return (
              <div key={col.key} className={`kanban-column ${col.cls}`}>
                <div className="kanban-column__header">
                  <span className="kanban-column__title">
                    <Icon size={14} /> {col.label}
                  </span>
                  <span className="kanban-column__count">{items.length}</span>
                </div>
                <div className="kanban-column__cards">
                  {items.length === 0 ? (
                    <div style={{ padding: 16, textAlign: 'center', color: 'var(--surface-400)', fontSize: 12 }}>
                      Không có ticket
                    </div>
                  ) : (
                    items.map((t, idx) => {
                      const pMeta = t.platformCode ? getPlatformMeta(t.platformCode) : null;
                      return (
                        <div
                          key={t.id}
                          className="kanban-card"
                          style={{ animationDelay: `${idx * 30}ms` }}
                          onClick={() => openTicketDetail(t)}
                        >
                          <div className="kanban-card__priority" style={{ display: 'flex', flexWrap: 'wrap', gap: 5, alignItems: 'center' }}>
                            <span className={`badge ${PRIORITY_BADGE[t.priority] || 'badge--muted'}`}>{t.priority}</span>
                            {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status) && (
                              <span
                                className={`badge ${t.isSlaBreached ? 'badge--urgent' : 'badge--muted'}`}
                                style={{ fontSize: 10 }}
                              >
                                {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status)}
                              </span>
                            )}
                            {pMeta && (
                              <span
                                className="tickets-platform-pill"
                                style={{ background: pMeta.bg, color: pMeta.color, fontSize: 10, padding: '1px 6px' }}
                              >
                                {pMeta.icon} {pMeta.shortName}
                              </span>
                            )}
                          </div>
                          {t.storeName && (
                            <div style={{ fontSize: 11, color: '#475569', fontWeight: 700, marginBottom: 4 }}>
                              🏬 {t.storeName}
                            </div>
                          )}
                          <div className="kanban-card__comment">
                            <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 4 }}>{'⭐'.repeat(t.reviewRating || 0)}</span>
                            &quot;{t.reviewComment || 'Không có nội dung'}&quot;
                          </div>
                          <div style={{ fontSize: 11, color: 'var(--surface-500)', marginBottom: 8 }}>
                            📦 {t.productName || 'Sản phẩm'}
                          </div>
                          <div className="kanban-card__footer">
                            <span style={{ fontWeight: 600, color: 'var(--surface-800)' }}>👤 {t.customerName || 'Khách hàng'}</span>
                            {t.assignedToName ? (
                              <span className="kanban-card__avatar" title={t.assignedToName}>{getInitial(t.assignedToName)}</span>
                            ) : (
                              <span style={{ fontSize: 11, color: 'var(--surface-400)' }}>Chưa gán</span>
                            )}
                          </div>
                        </div>
                      );
                    })
                  )}
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        /* Table View */
        <div className="tickets-table-wrapper">
          <table className="tickets-table">
            <thead>
              <tr>
                <th>Khách hàng</th>
                <th>Sàn · Gian hàng &amp; Sản phẩm</th>
                <th>Nội dung Đánh giá</th>
                <th>Mức ưu tiên</th>
                <th>Trạng thái</th>
                <th>Nhân viên CSKH</th>
                <th style={{ textAlign: 'right' }}>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {filteredTickets.length === 0 ? (
                <tr><td colSpan={7}><div className="empty-state">Không có ticket nào.</div></td></tr>
              ) : (
                filteredTickets.map((t) => {
                  const pMeta = t.platformCode ? getPlatformMeta(t.platformCode) : null;
                  return (
                    <tr key={t.id} onClick={() => openTicketDetail(t)} style={{ cursor: 'pointer' }}>
                      <td className="tickets-table__customer">{t.customerName || 'Khách hàng'}</td>
                      <td>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 6, marginBottom: 3, flexWrap: 'wrap' }}>
                          {pMeta && (
                            <span className="tickets-platform-pill" style={{ background: pMeta.bg, color: pMeta.color, fontSize: 10 }}>
                              {pMeta.icon} {pMeta.shortName}
                            </span>
                          )}
                          <span style={{ fontSize: 11.5, fontWeight: 700, color: '#334155' }}>{t.storeName}</span>
                        </div>
                        <div style={{ fontSize: 12, color: 'var(--surface-600)' }}>{t.productName || 'Sản phẩm'}</div>
                      </td>
                      <td className="tickets-table__comment">
                        <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 4 }}>{'⭐'.repeat(t.reviewRating || 0)}</span>
                        &quot;{t.reviewComment}&quot;
                      </td>
                      <td>
                        <div style={{ display: 'flex', flexDirection: 'column', gap: 4, alignItems: 'flex-start' }}>
                          <span className={`badge ${PRIORITY_BADGE[t.priority] || 'badge--muted'}`}>{t.priority}</span>
                          {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status) && (
                            <span className={`badge ${t.isSlaBreached ? 'badge--urgent' : 'badge--muted'}`} style={{ fontSize: 10 }}>
                              {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status)}
                            </span>
                          )}
                        </div>
                      </td>
                      <td>
                        <select
                          className="customer-risk-select"
                          value={t.status}
                          onClick={(e) => e.stopPropagation()}
                          onChange={(e) => handleStatusChange(t.id, e.target.value, e)}
                        >
                          <option value="OPEN">OPEN (Đang mở)</option>
                          <option value="IN_PROGRESS">IN_PROGRESS (Đang xử lý)</option>
                          <option value="RESOLVED">RESOLVED (Đã giải quyết)</option>
                          <option value="CLOSED">CLOSED (Đã đóng)</option>
                        </select>
                      </td>
                      <td style={{ color: t.assignedToName ? 'var(--surface-700)' : 'var(--surface-400)', fontWeight: 600 }}>
                        {t.assignedToName || 'Chưa gán'}
                      </td>
                      <td className="tickets-table__actions" onClick={(e) => e.stopPropagation()}>
                        <button className="btn btn--primary btn--sm" onClick={() => openTicketDetail(t)}>Xử lý Ticket</button>
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      )}

      {/* Resolve Modal */}
      {selectedTicket && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setSelectedTicket(null)}>
          <div className="modal-content animate-scale-in" style={{ maxWidth: 560 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700, color: 'var(--surface-900)' }}>
                <Headset size={18} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8, color: 'var(--brand-600)' }} />
                Chi Tiết &amp; Xử Lý Ticket CSKH #{selectedTicket.id}
              </h3>
              <button className="review-detail__close" onClick={() => setSelectedTicket(null)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: 'var(--surface-400)', padding: 4 }}>
                <X size={18} />
              </button>
            </div>

            <div className="resolve-modal__review" style={{ background: 'var(--surface-50)', padding: 14, borderRadius: 'var(--radius-md)', border: '1px solid var(--surface-200)', marginBottom: 16 }}>
              <div style={{ display: 'flex', gap: 8, marginBottom: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                <span className={`badge ${PRIORITY_BADGE[selectedTicket.priority] || 'badge--muted'}`}>{selectedTicket.priority}</span>
                <span className={`badge ${STATUS_BADGE[selectedTicket.status] || 'badge--muted'}`}>{selectedTicket.status}</span>
                {selectedTicket.platformCode && (
                  <span
                    className="tickets-platform-pill"
                    style={{
                      background: getPlatformMeta(selectedTicket.platformCode).bg,
                      color: getPlatformMeta(selectedTicket.platformCode).color,
                    }}
                  >
                    {getPlatformMeta(selectedTicket.platformCode).icon} {getPlatformMeta(selectedTicket.platformCode).shortName}
                  </span>
                )}
                {formatSlaCountdown(selectedTicket.dueAt, selectedTicket.isSlaBreached, selectedTicket.status) && (
                  <span className={`badge ${selectedTicket.isSlaBreached ? 'badge--urgent' : 'badge--muted'}`}>
                    {formatSlaCountdown(selectedTicket.dueAt, selectedTicket.isSlaBreached, selectedTicket.status)}
                  </span>
                )}
                {selectedTicket.escalatedAt && (
                  <span className="badge badge--urgent" title={selectedTicket.escalatedAt}>
                    Đã leo thang SLA
                  </span>
                )}
                <span style={{ fontSize: 12, color: 'var(--surface-600)', fontWeight: 700 }}>🏬 {selectedTicket.storeName}</span>
              </div>
              {selectedTicket.dueAt && (
                <div style={{ fontSize: 12, color: 'var(--surface-500)', marginBottom: 4 }}>
                  Hạn SLA: <strong>{new Date(selectedTicket.dueAt).toLocaleString('vi-VN')}</strong>
                </div>
              )}
              <div style={{ fontSize: 13, color: 'var(--surface-800)', marginBottom: 4 }}>
                Khách hàng: <strong>{selectedTicket.customerName}</strong> · Sản phẩm: <strong>{selectedTicket.productName || 'Sản phẩm'}</strong>
              </div>
              <div style={{ display: 'flex', alignItems: 'center', gap: 10, marginTop: 8, marginBottom: 8, flexWrap: 'wrap' }}>
                <label htmlFor="ticket-assign-select" style={{ fontSize: 12, fontWeight: 700, color: 'var(--surface-600)' }}>
                  Nhân viên CSKH phụ trách:
                </label>
                <select
                  id="ticket-assign-select"
                  className="filter-select"
                  aria-label="Phân công nhân viên CSKH"
                  value={selectedTicket.assignedToId ?? ''}
                  disabled={assigningTicket}
                  onChange={(e) => handleAssignTicket(selectedTicket.id, e.target.value)}
                  style={{ minWidth: 220, height: 32, fontSize: 12 }}
                >
                  <option value="">-- Chưa phân công --</option>
                  {assignableUsers.map((u) => {
                    const displayName = u.fullName ?? u.full_name ?? u.username ?? `User #${u.id}`;
                    const roleLabel = u.role ? ` (${u.role})` : '';
                    return (
                      <option key={u.id} value={u.id}>
                        {displayName}{roleLabel}
                      </option>
                    );
                  })}
                </select>
                {selectedTicket.assignedToName && assignableUsers.length === 0 && (
                  <span style={{ fontSize: 12, color: 'var(--surface-700)', fontWeight: 600 }}>
                    Đang gán: {selectedTicket.assignedToName}
                  </span>
                )}
              </div>
              <div style={{ marginTop: 6, fontSize: 13, fontStyle: 'italic', color: 'var(--surface-700)', background: '#fff', padding: 10, borderRadius: 'var(--radius-sm)', border: '1px solid var(--surface-200)' }}>
                <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 6 }}>{'⭐'.repeat(selectedTicket.reviewRating || 0)}</span>
                &quot;{selectedTicket.reviewComment}&quot;
              </div>
              {selectedTicket.aiAnalysis && (
                <div style={{ marginTop: 10, fontSize: 12, color: '#3730a3', background: '#e0e7ff', padding: 8, borderRadius: 'var(--radius-sm)' }}>
                  <Sparkles size={12} style={{ display: 'inline', marginRight: 4 }} /> <strong>Phân tích AI:</strong> {selectedTicket.aiAnalysis}
                </div>
              )}
            </div>

            <form onSubmit={handleSaveTicket}>
              <div style={{ marginBottom: 16 }}>
                <label style={{ display: 'block', fontSize: 13, fontWeight: 600, color: 'var(--surface-700)', marginBottom: 6 }}>
                  Chuyển Trạng Thái Ticket
                </label>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                  {['OPEN', 'IN_PROGRESS', 'RESOLVED', 'CLOSED'].map((st) => (
                    <button
                      key={st}
                      type="button"
                      className={`btn btn--sm ${draftStatus === st ? 'btn--primary' : 'btn--secondary'}`}
                      onClick={() => setDraftStatus(st)}
                    >
                      {st}
                    </button>
                  ))}
                </div>
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Ghi chú giải quyết / Phương án xử lý CSKH (tùy chọn)</label>
                <textarea
                  className="input"
                  rows={4}
                  value={resolutionNotes}
                  onChange={(e) => setResolutionNotes(e.target.value)}
                  placeholder="Ví dụ: Đã gọi điện xin lỗi khách hàng, đổi lại sản phẩm mới và tặng voucher 20k..."
                  style={{ resize: 'vertical' }}
                />
              </div>

              <div className="tpl-form__actions" style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 16 }}>
                <button type="button" className="btn btn--secondary" onClick={() => setSelectedTicket(null)}>Đóng</button>
                <button type="submit" className="btn btn--primary" disabled={savingTicket}>
                  <CheckCircle2 size={14} /> {savingTicket ? 'Đang lưu...' : 'Lưu thay đổi'}
                </button>
              </div>
            </form>

            {/* Internal CSKH Comments Thread (NV7-D) */}
            <div style={{ marginTop: 18, paddingTop: 14, borderTop: '1px solid #e2e8f0' }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 13, fontWeight: 700, color: '#1e293b', marginBottom: 10 }}>
                <MessageSquare size={14} color="#4f46e5" />
                Trao đổi nội bộ CSKH ({comments.length})
              </div>
              <div style={{ maxHeight: 150, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 6, marginBottom: 10 }}>
                {comments.length === 0 ? (
                  <div style={{ fontSize: 12, color: '#94a3b8' }}>Chưa có ghi chú nội bộ nào trên Ticket này.</div>
                ) : (
                  comments.map((c) => (
                    <div key={c.id} style={{ background: '#f8fafc', border: '1px solid #e2e8f0', borderRadius: 6, padding: '8px 10px', fontSize: 12.5 }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 4, fontSize: 11, color: '#64748b' }}>
                        <strong>{c.authorName ?? c.author_name ?? 'CSKH'}</strong>
                        <span>{(c.createdAt ?? c.created_at) ? new Date(c.createdAt ?? c.created_at).toLocaleString('vi-VN') : ''}</span>
                      </div>
                      <div style={{ color: '#334155' }}>{c.content}</div>
                    </div>
                  ))
                )}
              </div>
              <form onSubmit={handleAddComment} style={{ display: 'flex', gap: 8 }}>
                <input
                  type="text"
                  className="input"
                  placeholder="Thêm ghi chú trao đổi nội bộ..."
                  value={commentText}
                  onChange={(e) => setCommentText(e.target.value)}
                  style={{ flex: 1 }}
                />
                <button type="submit" className="btn btn--secondary btn--sm" disabled={postingComment || !commentText.trim()}>
                  <Send size={13} /> {postingComment ? '...' : 'Gửi'}
                </button>
              </form>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
