import { useState, useMemo } from 'react';
import {
  Headset, CheckCircle2, Clock, LayoutGrid, Table2, X,
  CircleAlert, Sparkles, Database, AlertCircle, MessageSquare, Send
} from 'lucide-react';
import ticketService from '../services/ticketService';
import storeService from '../services/storeService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import './TicketsPage.css';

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

function mapTicketDto(t) {
  return {
    ...t,
    customerName: t.customerName ?? t.customer_name ?? '',
    reviewId: t.reviewId ?? t.review_id ?? null,
    reviewRating: t.reviewRating ?? t.review_rating ?? 0,
    reviewComment: t.reviewComment ?? t.review_comment ?? '',
    productName: t.productName ?? t.product_name ?? '',
    storeName: t.storeName ?? t.store_name ?? '',
    assignedToName: t.assignedToName ?? t.assigned_to_name ?? '',
    createdAt: t.createdAt ?? t.created_at ?? null,
    resolvedAt: t.resolvedAt ?? t.resolved_at ?? null,
    resolutionNotes: t.resolutionNotes ?? t.resolution_notes ?? '',
    dueAt: t.dueAt ?? t.due_at ?? null,
    isSlaBreached: Boolean(t.isSlaBreached ?? t.is_sla_breached),
    escalatedAt: t.escalatedAt ?? t.escalated_at ?? null,
    aiAnalysis: t.aiAnalysis ?? t.ai_analysis ?? '',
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
  const [seeding, setSeeding] = useState(false);
  const [mutationError, setMutationError] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [selectedTicket, setSelectedTicket] = useState(null);
  const [resolutionNotes, setResolutionNotes] = useState('');
  const [comments, setComments] = useState([]);
  const [commentText, setCommentText] = useState('');
  const [postingComment, setPostingComment] = useState(false);
  const [viewMode, setViewMode] = useState('kanban'); // 'kanban' | 'table'

  const ticketsQuery = useAppQuery({
    queryKey: ['tickets', statusFilter || ''],
    queryFn: () => ticketService.getTickets({ pageSize: 100, status: statusFilter || undefined }),
  });

  const statsQuery = useAppQuery({
    queryKey: ['ticket-stats'],
    queryFn: () => ticketService.getStats().catch(() => null),
  });

  const tickets = useMemo(
    () => (Array.isArray(ticketsQuery.data?.items) ? ticketsQuery.data.items.map(mapTicketDto) : []),
    [ticketsQuery.data]
  );
  const serverStats = statsQuery.data ?? null;
  const loading = ticketsQuery.isLoading;
  const errorMessage = mutationError
    || (ticketsQuery.error ? (ticketsQuery.error?.message || 'Không thể tải danh sách Ticket từ máy chủ.') : '');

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

  async function openTicketDetail(ticket) {
    setSelectedTicket(ticket);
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
        if (mapped.resolutionNotes) {
          setResolutionNotes(mapped.resolutionNotes);
        }
      }
      if (Array.isArray(commentList)) setComments(commentList);
    } catch {
      // Keep list item details when offline or fallback mock is active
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

  async function handleResolve(e) {
    e.preventDefault();
    if (!selectedTicket || !resolutionNotes.trim()) return;
    try {
      await ticketService.resolveTicket(selectedTicket.id, resolutionNotes);
      await loadData();
      alert('Đã giải quyết ticket thành công!');
      setSelectedTicket(null);
      setResolutionNotes('');
    } catch (err) {
      alert('Lỗi: ' + (err?.message || 'Không thể giải quyết ticket'));
    }
  }

  async function handleStatusChange(ticketId, newStatus, e) {
    if (e) e.stopPropagation();
    try {
      await ticketService.updateStatus(ticketId, newStatus);
      await loadData();
      if (selectedTicket?.id === ticketId) {
        setSelectedTicket(prev => prev ? { ...prev, status: newStatus } : null);
      }
    } catch (err) {
      console.error(err);
      alert('Không thể cập nhật trạng thái: ' + (err?.message || 'Lỗi máy chủ'));
    }
  }

  // Calculate live stats from server stats or tickets list
  const openCount = serverStats?.open_count ?? serverStats?.openCount ?? tickets.filter(t => t.status === 'OPEN').length;
  const inProgressCount = serverStats?.in_progress_count ?? serverStats?.inProgressCount ?? tickets.filter(t => t.status === 'IN_PROGRESS').length;
  const resolvedCount = serverStats?.resolved_count ?? serverStats?.resolvedCount ?? tickets.filter(t => t.status === 'RESOLVED').length;
  const urgentCount = serverStats?.urgent_count ?? serverStats?.urgentCount ?? tickets.filter(t => t.priority === 'URGENT' || t.priority === 'HIGH').length;
  const slaBreachedCount = serverStats?.sla_breached_count ?? serverStats?.slaBreachedCount ?? tickets.filter(t => t.isSlaBreached).length;

  const statCards = [
    { key: 'open', label: 'Ticket Đang Mở', value: openCount, cls: 'ticket-stat-card--open' },
    { key: 'progress', label: 'Đang Xử Lý', value: inProgressCount, cls: 'ticket-stat-card--progress' },
    { key: 'resolved', label: 'Đã Giải Quyết', value: resolvedCount, cls: 'ticket-stat-card--resolved' },
    { key: 'urgent', label: 'Ưu Tiên Gấp', value: urgentCount, cls: 'ticket-stat-card--urgent' },
    { key: 'sla', label: 'Vi Phạm SLA', value: slaBreachedCount, cls: 'ticket-stat-card--urgent' },
  ];

  // Group tickets by status for Kanban
  const filteredTickets = statusFilter ? tickets.filter(t => t.status === statusFilter) : tickets;

  const groupedTickets = {};
  KANBAN_COLUMNS.forEach((col) => { groupedTickets[col.key] = []; });
  filteredTickets.forEach((t) => {
    if (groupedTickets[t.status]) groupedTickets[t.status].push(t);
    else if (groupedTickets.OPEN) groupedTickets.OPEN.push(t);
  });

  return (
    <div className="tickets-page">
      {/* Header */}
      <div className="tickets-page__header" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: 12 }}>
        <div>
          <h1 className="tickets-page__title">
            <Headset size={22} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8 }} />
            Hệ thống Ticket CSKH & Khiếu Nại
          </h1>
          <p className="tickets-page__subtitle">Tự động tạo ticket từ đánh giá tiêu cực · Phân công & theo dõi tiến độ xử lý khiếu nại</p>
        </div>
        {tickets.length === 0 && !loading && (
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

      {/* Stats Grid */}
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
            const count = f ? tickets.filter(t => t.status === f).length : tickets.length;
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
                    items.map((t, idx) => (
                      <div
                        key={t.id}
                        className="kanban-card"
                        style={{ animationDelay: `${idx * 40}ms` }}
                        onClick={() => openTicketDetail(t)}
                      >
                        <div className="kanban-card__priority">
                          <span className={`badge ${PRIORITY_BADGE[t.priority] || 'badge--muted'}`}>{t.priority}</span>
                          {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status) && (
                            <span
                              className={`badge ${t.isSlaBreached ? 'badge--urgent' : 'badge--muted'}`}
                              style={{ fontSize: 10 }}
                            >
                              {formatSlaCountdown(t.dueAt, t.isSlaBreached, t.status)}
                            </span>
                          )}
                          <span style={{ fontSize: 11, color: 'var(--surface-500)', fontWeight: 600 }}>{t.storeName}</span>
                        </div>
                        <div className="kanban-card__comment">
                          <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 4 }}>{'⭐'.repeat(t.reviewRating || 0)}</span>
                          "{t.reviewComment || 'Không có nội dung'}"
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
                    ))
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
                <th>Sản phẩm & Gian hàng</th>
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
                filteredTickets.map((t) => (
                  <tr key={t.id} onClick={() => openTicketDetail(t)} style={{ cursor: 'pointer' }}>
                    <td className="tickets-table__customer">{t.customerName || 'Khách hàng'}</td>
                    <td>
                      <div style={{ fontWeight: 600, color: 'var(--surface-900)' }}>{t.productName}</div>
                      <div style={{ fontSize: 11, color: 'var(--surface-400)' }}>{t.storeName}</div>
                    </td>
                    <td className="tickets-table__comment">
                      <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 4 }}>{'⭐'.repeat(t.reviewRating || 0)}</span>
                      "{t.reviewComment}"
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
                ))
              )}
            </tbody>
          </table>
        </div>
      )}

      {/* Resolve Modal */}
      {selectedTicket && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setSelectedTicket(null)}>
          <div className="modal-content animate-scale-in" style={{ maxWidth: 540 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 16 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700, color: 'var(--surface-900)' }}>
                <Headset size={18} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8, color: 'var(--brand-600)' }} />
                Chi Tiết & Xử Lý Ticket CSKH #{selectedTicket.id}
              </h3>
              <button className="review-detail__close" onClick={() => setSelectedTicket(null)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: 'var(--surface-400)', padding: 4 }}>
                <X size={18} />
              </button>
            </div>

            <div className="resolve-modal__review" style={{ background: 'var(--surface-50)', padding: 14, borderRadius: 'var(--radius-md)', border: '1px solid var(--surface-200)', marginBottom: 16 }}>
              <div style={{ display: 'flex', gap: 8, marginBottom: 8, flexWrap: 'wrap' }}>
                <span className={`badge ${PRIORITY_BADGE[selectedTicket.priority] || 'badge--muted'}`}>{selectedTicket.priority}</span>
                <span className={`badge ${STATUS_BADGE[selectedTicket.status] || 'badge--muted'}`}>{selectedTicket.status}</span>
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
                <span style={{ fontSize: 12, color: 'var(--surface-500)', alignSelf: 'center', fontWeight: 600 }}>🏬 {selectedTicket.storeName}</span>
              </div>
              {selectedTicket.dueAt && (
                <div style={{ fontSize: 12, color: 'var(--surface-500)', marginBottom: 4 }}>
                  Hạn SLA: <strong>{new Date(selectedTicket.dueAt).toLocaleString('vi-VN')}</strong>
                </div>
              )}
              <div style={{ fontSize: 13, color: 'var(--surface-800)', marginBottom: 4 }}>
                Khách hàng: <strong>{selectedTicket.customerName}</strong> · Sản phẩm: <strong>{selectedTicket.productName}</strong>
              </div>
              <div style={{ marginTop: 6, fontSize: 13, fontStyle: 'italic', color: 'var(--surface-700)', background: '#fff', padding: 10, borderRadius: 'var(--radius-sm)', border: '1px solid var(--surface-200)' }}>
                <span style={{ color: '#f59e0b', fontWeight: 700, marginRight: 6 }}>{'⭐'.repeat(selectedTicket.reviewRating || 0)}</span>
                "{selectedTicket.reviewComment}"
              </div>
              {selectedTicket.aiAnalysis && (
                <div style={{ marginTop: 10, fontSize: 12, color: '#3730a3', background: '#e0e7ff', padding: 8, borderRadius: 'var(--radius-sm)' }}>
                  <Sparkles size={12} style={{ display: 'inline', marginRight: 4 }} /> <strong>Phân tích AI:</strong> {selectedTicket.aiAnalysis}
                </div>
              )}
            </div>

            <div style={{ marginBottom: 16 }}>
              <label style={{ display: 'block', fontSize: 13, fontWeight: 600, color: 'var(--surface-700)', marginBottom: 6 }}>
                Chuyển Trạng Thái Ticket
              </label>
              <div style={{ display: 'flex', gap: 8 }}>
                {['OPEN', 'IN_PROGRESS', 'RESOLVED', 'CLOSED'].map((st) => (
                  <button
                    key={st}
                    type="button"
                    className={`btn btn--sm ${selectedTicket.status === st ? 'btn--primary' : 'btn--secondary'}`}
                    onClick={(e) => handleStatusChange(selectedTicket.id, st, e)}
                  >
                    {st}
                  </button>
                ))}
              </div>
            </div>

            <form onSubmit={handleResolve}>
              <div className="tpl-form__group">
                <label className="tpl-form__label">Ghi chú giải quyết / Phương án xử lý CSKH</label>
                <textarea
                  className="input"
                  rows={4}
                  required
                  value={resolutionNotes}
                  onChange={(e) => setResolutionNotes(e.target.value)}
                  placeholder="Ví dụ: Đã gọi điện xin lỗi khách hàng, đổi lại sản phẩm mới và tặng voucher 20k..."
                  style={{ resize: 'vertical' }}
                />
              </div>

              <div className="tpl-form__actions" style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 16 }}>
                <button type="button" className="btn btn--secondary" onClick={() => setSelectedTicket(null)}>Đóng</button>
                <button type="submit" className="btn btn--primary">
                  <CheckCircle2 size={14} /> Xử lý & Đánh dấu Đã giải quyết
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
