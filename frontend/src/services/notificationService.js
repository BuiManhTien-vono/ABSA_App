// src/services/notificationService.js
import * as signalR from '@microsoft/signalr';
import apiClient from './apiClient';

const STORAGE_KEY = 'absa_notifications_data';
const UNREAD_KEY = 'absa_notifications_unread_count';
const EVENT_KEY = 'absa_notifications_changed';
const API_BASE = import.meta.env.VITE_API_BASE_URL || 'http://localhost:5058';

const DEFAULT_NOTIFICATIONS = [];

function mapBackendNotification(n) {
  const createdAt = n.created_at ?? n.createdAt ?? new Date().toISOString();
  const typeRaw = (n.type || 'SYSTEM').toUpperCase();
  const severity = (n.severity || 'INFO').toUpperCase();

  let uiType = 'system';
  let category = 'system';
  let link = '/overview';

  if (typeRaw === 'NEGATIVE_SPIKE' || typeRaw === 'SLA_BREACHED' || severity === 'CRITICAL') {
    uiType = 'warning';
    category = typeRaw === 'SLA_BREACHED' ? 'ticket' : 'ai_alert';
    link = typeRaw === 'SLA_BREACHED' ? '/tickets' : '/reviews?sentiment=NEG';
  } else if (typeRaw === 'TICKET_CREATED' || typeRaw === 'TICKET_ASSIGNED') {
    uiType = 'ticket';
    category = 'ticket';
    link = '/tickets';
  } else if (typeRaw === 'NEGATIVE_REVIEW') {
    uiType = 'review';
    category = 'review';
    link = '/reviews?sentiment=NEG';
  }

  return {
    id: n.id,
    type: uiType,
    rawType: typeRaw,
    severity,
    category,
    title: n.title,
    message: n.message,
    referenceId: n.reference_id ?? n.referenceId,
    referenceType: n.reference_type ?? n.referenceType,
    timestamp: new Date(createdAt).getTime(),
    timeText: formatRelativeTime(createdAt),
    read: Boolean(n.is_read ?? n.isRead),
    link,
  };
}

function formatRelativeTime(iso) {
  const ts = new Date(iso).getTime();
  if (Number.isNaN(ts)) return 'Vừa xong';
  const diffSec = Math.max(0, Math.floor((Date.now() - ts) / 1000));
  if (diffSec < 60) return 'Vừa xong';
  if (diffSec < 3600) return `${Math.floor(diffSec / 60)} phút trước`;
  if (diffSec < 86400) return `${Math.floor(diffSec / 3600)} giờ trước`;
  return `${Math.floor(diffSec / 86400)} ngày trước`;
}

class NotificationService {
  constructor() {
    this.connection = null;
    this.startingPromise = null;
  }

  getNotifications() {
    try {
      const data = JSON.parse(localStorage.getItem(STORAGE_KEY) || '[]');
      return Array.isArray(data) ? data : DEFAULT_NOTIFICATIONS;
    } catch {
      return DEFAULT_NOTIFICATIONS;
    }
  }

  saveNotifications(list, unreadOverride = null) {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(list));
    const unread = unreadOverride !== null
      ? unreadOverride
      : list.filter((n) => !n.read).length;
    localStorage.setItem(UNREAD_KEY, String(unread));
    if (typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent(EVENT_KEY, { detail: list }));
    }
  }

  getUnreadCount() {
    const raw = localStorage.getItem(UNREAD_KEY);
    if (raw !== null && !Number.isNaN(Number(raw))) {
      return Number(raw);
    }
    return this.getNotifications().filter((n) => !n.read).length;
  }

  async syncFromServer(unreadOnly = false) {
    if (!localStorage.getItem('absa_token')) return this.getNotifications();
    try {
      const res = await apiClient.get(`/api/v1/notifications?page=1&pageSize=30&unreadOnly=${unreadOnly}`);
      const mapped = (res?.items || []).map(mapBackendNotification);
      const unread = res?.unread_count ?? res?.unreadCount ?? mapped.filter((n) => !n.read).length;
      this.saveNotifications(mapped, unread);
      return mapped;
    } catch {
      return this.getNotifications();
    }
  }

  async startRealtime() {
    const token = localStorage.getItem('absa_token');
    if (!token) return;
    if (this.connection && this.connection.state === signalR.HubConnectionState.Connected) return;
    if (this.startingPromise) return this.startingPromise;

    this.startingPromise = (async () => {
      try {
        const connection = new signalR.HubConnectionBuilder()
          .withUrl(`${API_BASE}/hubs/notifications`, {
            accessTokenFactory: () => localStorage.getItem('absa_token') || '',
          })
          .withAutomaticReconnect()
          .configureLogging(signalR.LogLevel.None)
          .build();

        connection.on('ReceiveNotification', (payload) => {
          const item = mapBackendNotification(payload);
          const current = this.getNotifications().filter((n) => n.id !== item.id);
          const updated = [item, ...current].slice(0, 50);
          const nextUnread = item.read ? this.getUnreadCount() : this.getUnreadCount() + 1;
          this.saveNotifications(updated, nextUnread);
        });

        await connection.start();
        this.connection = connection;
      } catch {
        // Bỏ qua lỗi kết nối SignalR khi backend offline hoặc trong môi trường test
      } finally {
        this.startingPromise = null;
      }
    })();

    return this.startingPromise;
  }

  async stopRealtime() {
    if (this.connection) {
      try {
        await this.connection.stop();
      } catch {
        // ignore
      } finally {
        this.connection = null;
      }
    }
  }

  markAsRead(id) {
    const current = this.getNotifications();
    const target = current.find((n) => n.id === id);
    const wasUnread = target && !target.read;
    const list = current.map((n) => (n.id === id ? { ...n, read: true } : n));
    const nextUnread = wasUnread ? Math.max(0, this.getUnreadCount() - 1) : this.getUnreadCount();
    this.saveNotifications(list, nextUnread);

    if (localStorage.getItem('absa_token') && id && !String(id).startsWith('notif-')) {
      apiClient.put(`/api/v1/notifications/${id}/read`, {}).catch(() => {});
    }
    return list;
  }

  markAllAsRead() {
    const list = this.getNotifications().map((n) => ({ ...n, read: true }));
    this.saveNotifications(list, 0);

    if (localStorage.getItem('absa_token')) {
      apiClient.put('/api/v1/notifications/read-all', {}).catch(() => {});
    }
    return list;
  }

  deleteNotification(id) {
    const list = this.getNotifications().filter((n) => n.id !== id);
    this.saveNotifications(list);
    return list;
  }

  clearAll() {
    this.saveNotifications([], 0);
    return [];
  }

  addNotification(notification) {
    const list = this.getNotifications();
    const newNotif = {
      id: notification.id || `notif-${Date.now()}`,
      timestamp: Date.now(),
      timeText: 'Vừa xong',
      read: false,
      ...notification,
    };
    list.unshift(newNotif);
    this.saveNotifications(list, this.getUnreadCount() + 1);
    return list;
  }

  subscribe(callback) {
    const handler = (e) => callback(e.detail || this.getNotifications());
    window.addEventListener(EVENT_KEY, handler);
    return () => window.removeEventListener(EVENT_KEY, handler);
  }
}

export const notificationService = new NotificationService();
export default notificationService;
