import { useEffect, useState } from 'react';
import {
  Lock, User, CheckCircle2, Bell, Mail, Sparkles, Monitor, Trash2, Download, RefreshCw, Send
} from 'lucide-react';
import userService from '../services/userService';
import settingsService from '../services/settingsService';
import inferenceService from '../services/inferenceService';
import { useAuth } from '../context/auth';

const DAYS_OF_WEEK = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

export default function SettingsPage() {
  const { user } = useAuth();
  const isAdmin = user?.role === 'ADMIN' || user?.role === 'SUPER_ADMIN';
  const [activeTab, setActiveTab] = useState('account');

  // Password state
  const [passData, setPassData] = useState({ currentPassword: '', newPassword: '', confirmPassword: '' });
  const [message, setMessage] = useState(null);
  const [error, setError] = useState(null);
  const [submitting, setSubmitting] = useState(false);

  // Active sessions (NV1-E)
  const [sessions, setSessions] = useState([]);
  const [sessionsLoading, setSessionsLoading] = useState(false);

  // Tenant settings (REQ-SYS-03)
  const [tenantCfg, setTenantCfg] = useState({
    negativeSpikeThreshold: 3,
    negativeSpikeWindowMinutes: 60,
    telegramBotToken: '',
    hasTelegramBotToken: false,
    telegramChatId: '',
    webhookUrl: '',
    weeklyDigestEnabled: false,
    weeklyDigestDayOfWeek: 'Monday',
    weeklyDigestHour: 8,
    weeklyDigestMinute: 0,
    weeklyDigestRecipientsText: '',
  });
  const [savingTenant, setSavingTenant] = useState(false);

  // Active Learning & Keyword Backfill (REQ-SYS-02)
  const [feedbackStats, setFeedbackStats] = useState(null);
  const [backfillResult, setBackfillResult] = useState(null);
  const [runningBackfill, setRunningBackfill] = useState(false);

  useEffect(() => {
    loadSessions();
    if (isAdmin) {
      loadTenantSettings();
      loadFeedbackStats();
    }
  }, [isAdmin]);

  async function loadSessions() {
    try {
      setSessionsLoading(true);
      const list = await settingsService.getActiveSessions();
      setSessions(Array.isArray(list) ? list : []);
    } catch {
      setSessions([]);
    } finally {
      setSessionsLoading(false);
    }
  }

  async function handleRevokeSession(sessionId) {
    try {
      await settingsService.revokeSession(sessionId);
      setSessions((prev) => prev.filter((s) => s.id !== sessionId));
      setMessage('Đã thu hồi phiên đăng nhập.');
    } catch (err) {
      setError(err?.message || 'Không thể thu hồi phiên.');
    }
  }

  async function loadTenantSettings() {
    try {
      const data = await settingsService.getTenantSettings();
      if (!data) return;
      const recips = data.weekly_digest_recipients ?? data.weeklyDigestRecipients ?? [];
      setTenantCfg({
        negativeSpikeThreshold: data.negative_spike_threshold ?? data.negativeSpikeThreshold ?? 3,
        negativeSpikeWindowMinutes: data.negative_spike_window_minutes ?? data.negativeSpikeWindowMinutes ?? 60,
        telegramBotToken: '',
        hasTelegramBotToken: Boolean(data.has_telegram_bot_token ?? data.hasTelegramBotToken),
        telegramChatId: data.telegram_chat_id ?? data.telegramChatId ?? '',
        webhookUrl: data.webhook_url ?? data.webhookUrl ?? '',
        weeklyDigestEnabled: Boolean(data.weekly_digest_enabled ?? data.weeklyDigestEnabled),
        weeklyDigestDayOfWeek: data.weekly_digest_day_of_week ?? data.weeklyDigestDayOfWeek ?? 'Monday',
        weeklyDigestHour: data.weekly_digest_hour ?? data.weeklyDigestHour ?? 8,
        weeklyDigestMinute: data.weekly_digest_minute ?? data.weeklyDigestMinute ?? 0,
        weeklyDigestRecipientsText: Array.isArray(recips) ? recips.join(', ') : '',
      });
    } catch {
      // keep defaults
    }
  }

  async function loadFeedbackStats() {
    try {
      const stats = await inferenceService.getFeedbackStats();
      setFeedbackStats(stats);
    } catch {
      setFeedbackStats(null);
    }
  }

  async function handleChangePassword(e) {
    e.preventDefault();
    setMessage(null);
    setError(null);

    if (passData.newPassword !== passData.confirmPassword) {
      setError('Mật khẩu mới và xác nhận mật khẩu không khớp.');
      return;
    }

    try {
      setSubmitting(true);
      await userService.changePassword({
        current_password: passData.currentPassword,
        new_password: passData.newPassword,
      });
      setMessage('Đổi mật khẩu thành công!');
      setPassData({ currentPassword: '', newPassword: '', confirmPassword: '' });
    } catch (err) {
      setError(err.message || 'Đổi mật khẩu thất bại.');
    } finally {
      setSubmitting(false);
    }
  }

  async function handleSaveTenantSettings(e) {
    e.preventDefault();
    setMessage(null);
    setError(null);
    try {
      setSavingTenant(true);
      const recipients = tenantCfg.weeklyDigestRecipientsText
        .split(/[\s,;]+/)
        .map((s) => s.trim())
        .filter(Boolean);
      const updated = await settingsService.updateTenantSettings({
        negative_spike_threshold: parseInt(tenantCfg.negativeSpikeThreshold, 10) || 3,
        negative_spike_window_minutes: parseInt(tenantCfg.negativeSpikeWindowMinutes, 10) || 60,
        telegram_bot_token: tenantCfg.telegramBotToken.trim() || null,
        telegram_chat_id: tenantCfg.telegramChatId.trim() || '',
        webhook_url: tenantCfg.webhookUrl.trim() || '',
        weekly_digest_enabled: Boolean(tenantCfg.weeklyDigestEnabled),
        weekly_digest_day_of_week: tenantCfg.weeklyDigestDayOfWeek,
        weekly_digest_hour: parseInt(tenantCfg.weeklyDigestHour, 10) || 8,
        weekly_digest_minute: parseInt(tenantCfg.weeklyDigestMinute, 10) || 0,
        weekly_digest_recipients: recipients,
      });
      setTenantCfg((prev) => ({
        ...prev,
        telegramBotToken: '',
        hasTelegramBotToken: Boolean(updated?.has_telegram_bot_token ?? updated?.hasTelegramBotToken ?? prev.hasTelegramBotToken),
      }));
      setMessage('Đã lưu cấu hình Tenant vào SQL Server!');
    } catch (err) {
      setError(err?.message || 'Không thể lưu cấu hình Tenant.');
    } finally {
      setSavingTenant(false);
    }
  }

  async function handleTestWebhook() {
    setMessage(null);
    setError(null);
    try {
      await settingsService.testWebhook();
      setMessage('Đã gửi cảnh báo thử nghiệm tới Webhook / Telegram!');
    } catch (err) {
      setError(err?.message || 'Gửi cảnh báo thử nghiệm thất bại.');
    }
  }

  async function handleTestWeeklyDigest() {
    setMessage(null);
    setError(null);
    try {
      const res = await settingsService.testWeeklyDigest();
      setMessage(`Đã gửi email Báo cáo Tuần thử nghiệm (${res?.recipient_count ?? 1} người nhận)!`);
    } catch (err) {
      setError(err?.message || 'Gửi Báo cáo Tuần thử nghiệm thất bại.');
    }
  }

  async function handleExportFeedback() {
    try {
      const blob = await inferenceService.exportFeedbackJsonl();
      const url = window.URL.createObjectURL(blob instanceof Blob ? blob : new Blob([blob]));
      const a = document.createElement('a');
      a.href = url;
      a.download = 'higen_absa_feedback.jsonl';
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.URL.revokeObjectURL(url);
    } catch (err) {
      setError(err?.message || 'Xuất JSONL thất bại.');
    }
  }

  async function handleBackfillKeywords() {
    try {
      setRunningBackfill(true);
      const res = await inferenceService.backfillKeywords();
      setBackfillResult(res);
      setMessage('Đã hoàn tất backfill từ khóa Word Cloud!');
    } catch (err) {
      setError(err?.message || 'Backfill từ khóa thất bại.');
    } finally {
      setRunningBackfill(false);
    }
  }

  return (
    <div style={{ padding: '24px', maxWidth: '820px', margin: '0 auto' }}>
      <h1 style={{ fontSize: '20px', fontWeight: 700, margin: '0 0 16px 0', color: '#0f172a' }}>
        Cài Đặt Hệ Thống & Bảo Mật
      </h1>

      {/* Tabs */}
      <div style={{ display: 'flex', gap: 8, marginBottom: 20, flexWrap: 'wrap' }}>
        <button
          type="button"
          className={`btn btn--sm ${activeTab === 'account' ? 'btn--primary' : 'btn--secondary'}`}
          onClick={() => { setActiveTab('account'); setMessage(null); setError(null); }}
        >
          <User size={14} /> Tài khoản & Bảo mật
        </button>
        {isAdmin && (
          <>
            <button
              type="button"
              className={`btn btn--sm ${activeTab === 'alerting' ? 'btn--primary' : 'btn--secondary'}`}
              onClick={() => { setActiveTab('alerting'); setMessage(null); setError(null); }}
            >
              <Bell size={14} /> Cảnh báo Đa kênh
            </button>
            <button
              type="button"
              className={`btn btn--sm ${activeTab === 'digest' ? 'btn--primary' : 'btn--secondary'}`}
              onClick={() => { setActiveTab('digest'); setMessage(null); setError(null); }}
            >
              <Mail size={14} /> Báo cáo Email Tuần
            </button>
            <button
              type="button"
              className={`btn btn--sm ${activeTab === 'ai' ? 'btn--primary' : 'btn--secondary'}`}
              onClick={() => { setActiveTab('ai'); setMessage(null); setError(null); }}
            >
              <Sparkles size={14} /> Active Learning & AI
            </button>
          </>
        )}
      </div>

      {message && (
        <div style={{ background: '#f0fdf4', color: '#15803d', padding: '10px 14px', borderRadius: '8px', fontSize: '13px', marginBottom: '16px', display: 'flex', alignItems: 'center', gap: '8px', border: '1px solid #bbf7d0' }}>
          <CheckCircle2 size={16} /> {message}
        </div>
      )}
      {error && (
        <div style={{ background: '#fef2f2', color: '#b91c1c', padding: '10px 14px', borderRadius: '8px', fontSize: '13px', marginBottom: '16px', border: '1px solid #fecaca' }}>
          {error}
        </div>
      )}

      {activeTab === 'account' && (
        <>
          <div style={{ background: '#fff', padding: '20px', borderRadius: '8px', border: '1px solid #e2e8f0', marginBottom: '20px' }}>
            <h2 style={{ fontSize: '15px', fontWeight: 600, color: '#0f172a', margin: '0 0 12px 0', display: 'flex', alignItems: 'center', gap: '8px' }}>
              <User size={18} /> Thông tin Tài Khoản
            </h2>
            <div style={{ fontSize: '13px', color: '#475569', display: 'grid', gridTemplateColumns: '120px 1fr', gap: '8px' }}>
              <strong>Họ và tên:</strong> <span>{user?.fullName || user?.full_name || 'N/A'}</span>
              <strong>Email:</strong> <span>{user?.email || 'N/A'}</span>
              <strong>Vai trò:</strong> <span style={{ fontWeight: 600, color: '#4f46e5' }}>{user?.role || 'STORE_MANAGER'}</span>
            </div>
          </div>

          <div style={{ background: '#fff', padding: '20px', borderRadius: '8px', border: '1px solid #e2e8f0', marginBottom: '20px' }}>
            <h2 style={{ fontSize: '15px', fontWeight: 600, color: '#0f172a', margin: '0 0 16px 0', display: 'flex', alignItems: 'center', gap: '8px' }}>
              <Lock size={18} /> Đổi Mật Khẩu (NV1-B)
            </h2>
            <form onSubmit={handleChangePassword}>
              <div style={{ marginBottom: '14px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 500, color: '#334155', marginBottom: '4px' }}>Mật khẩu hiện tại</label>
                <input
                  type="password"
                  required
                  value={passData.currentPassword}
                  onChange={(e) => setPassData({ ...passData, currentPassword: e.target.value })}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid #cbd5e1', fontSize: '13px' }}
                />
              </div>
              <div style={{ marginBottom: '14px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 500, color: '#334155', marginBottom: '4px' }}>Mật khẩu mới</label>
                <input
                  type="password"
                  required
                  minLength={6}
                  value={passData.newPassword}
                  onChange={(e) => setPassData({ ...passData, newPassword: e.target.value })}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid #cbd5e1', fontSize: '13px' }}
                />
              </div>
              <div style={{ marginBottom: '20px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 500, color: '#334155', marginBottom: '4px' }}>Xác nhận mật khẩu mới</label>
                <input
                  type="password"
                  required
                  minLength={6}
                  value={passData.confirmPassword}
                  onChange={(e) => setPassData({ ...passData, confirmPassword: e.target.value })}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid #cbd5e1', fontSize: '13px' }}
                />
              </div>
              <button
                type="submit"
                disabled={submitting}
                style={{ width: '100%', padding: '10px', borderRadius: '6px', background: '#4f46e5', color: '#fff', border: 'none', fontSize: '13px', fontWeight: 500, cursor: 'pointer' }}
              >
                {submitting ? 'Đang lưu...' : 'Đổi Mật Khẩu'}
              </button>
            </form>
          </div>

          <div style={{ background: '#fff', padding: '20px', borderRadius: '8px', border: '1px solid #e2e8f0' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <h2 style={{ fontSize: '15px', fontWeight: 600, color: '#0f172a', margin: 0, display: 'flex', alignItems: 'center', gap: 8 }}>
                <Monitor size={18} /> Phiên đăng nhập đang hoạt động (NV1-E)
              </h2>
              <button type="button" className="btn btn--secondary btn--sm" onClick={loadSessions} disabled={sessionsLoading}>
                <RefreshCw size={13} /> Làm mới
              </button>
            </div>
            {sessions.length === 0 ? (
              <p style={{ fontSize: 13, color: '#64748b', margin: 0 }}>Không có phiên RefreshToken đang hoạt động.</p>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {sessions.map((s) => (
                  <div key={s.id} style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 12px', background: '#f8fafc', borderRadius: 6, border: '1px solid #e2e8f0', fontSize: 12.5 }}>
                    <div>
                      <div style={{ fontWeight: 600 }}>
                        IP: {s.createdByIp ?? s.created_by_ip ?? 'Unknown'}
                        {(s.isCurrent ?? s.is_current) && (
                          <span className="badge badge--pos" style={{ marginLeft: 8, fontSize: 10 }}>Phiên hiện tại</span>
                        )}
                      </div>
                      <div style={{ color: '#64748b', fontSize: 11.5 }}>
                        Hết hạn: {(s.expiresAt ?? s.expires_at) ? new Date(s.expiresAt ?? s.expires_at).toLocaleString('vi-VN') : '-'}
                      </div>
                    </div>
                    <button type="button" className="btn btn--secondary btn--sm" onClick={() => handleRevokeSession(s.id)} style={{ color: '#dc2626' }}>
                      <Trash2 size={13} /> Thu hồi
                    </button>
                  </div>
                ))}
              </div>
            )}
          </div>
        </>
      )}

      {activeTab === 'alerting' && isAdmin && (
        <form onSubmit={handleSaveTenantSettings} style={{ background: '#fff', padding: 20, borderRadius: 8, border: '1px solid #e2e8f0' }}>
          <h2 style={{ fontSize: 15, fontWeight: 600, margin: '0 0 16px' }}>Cấu hình Cảnh báo Đột biến & Kênh ngoài (Telegram / Webhook)</h2>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 14, marginBottom: 14 }}>
            <div>
              <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Ngưỡng Negative Spike (lượt)</label>
              <input
                type="number"
                min={1}
                max={100}
                className="input"
                value={tenantCfg.negativeSpikeThreshold}
                onChange={(e) => setTenantCfg((p) => ({ ...p, negativeSpikeThreshold: e.target.value }))}
              />
            </div>
            <div>
              <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Cửa sổ thời gian (phút)</label>
              <input
                type="number"
                min={5}
                max={1440}
                className="input"
                value={tenantCfg.negativeSpikeWindowMinutes}
                onChange={(e) => setTenantCfg((p) => ({ ...p, negativeSpikeWindowMinutes: e.target.value }))}
              />
            </div>
          </div>

          <div style={{ marginBottom: 14 }}>
            <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>
              Telegram Bot Token {tenantCfg.hasTelegramBotToken && <span className="badge badge--pos">Đã lưu mã hóa</span>}
            </label>
            <input
              type="password"
              className="input"
              placeholder={tenantCfg.hasTelegramBotToken ? 'Để trống nếu giữ nguyên token hiện tại...' : '123456:ABC-DEF...'}
              value={tenantCfg.telegramBotToken}
              onChange={(e) => setTenantCfg((p) => ({ ...p, telegramBotToken: e.target.value }))}
            />
          </div>

          <div style={{ marginBottom: 14 }}>
            <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Telegram Chat ID</label>
            <input
              type="text"
              className="input"
              placeholder="-1001234567890"
              value={tenantCfg.telegramChatId}
              onChange={(e) => setTenantCfg((p) => ({ ...p, telegramChatId: e.target.value }))}
            />
          </div>

          <div style={{ marginBottom: 18 }}>
            <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Generic Webhook URL (Slack / Zalo OA / MS Teams / n8n)</label>
            <input
              type="url"
              className="input"
              placeholder="https://hooks.example.com/absa-alerts"
              value={tenantCfg.webhookUrl}
              onChange={(e) => setTenantCfg((p) => ({ ...p, webhookUrl: e.target.value }))}
            />
          </div>

          <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10 }}>
            <button type="button" className="btn btn--secondary" onClick={handleTestWebhook}>
              <Send size={14} /> Gửi thử Cảnh báo
            </button>
            <button type="submit" className="btn btn--primary" disabled={savingTenant}>
              {savingTenant ? 'Đang lưu...' : 'Lưu Cấu hình Cảnh báo'}
            </button>
          </div>
        </form>
      )}

      {activeTab === 'digest' && isAdmin && (
        <form onSubmit={handleSaveTenantSettings} style={{ background: '#fff', padding: 20, borderRadius: 8, border: '1px solid #e2e8f0' }}>
          <h2 style={{ fontSize: 15, fontWeight: 600, margin: '0 0 16px' }}>Lịch Gửi Báo cáo Quản trị BI Tự động (Weekly Digest)</h2>
          <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 13, fontWeight: 600, marginBottom: 14, cursor: 'pointer' }}>
            <input
              type="checkbox"
              checked={tenantCfg.weeklyDigestEnabled}
              onChange={(e) => setTenantCfg((p) => ({ ...p, weeklyDigestEnabled: e.target.checked }))}
            />
            Bật gửi Báo cáo BI hàng tuần (đính kèm XLSX &amp; PDF)
          </label>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 100px 100px', gap: 12, marginBottom: 14 }}>
            <div>
              <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Thứ trong tuần</label>
              <select
                className="input"
                value={tenantCfg.weeklyDigestDayOfWeek}
                onChange={(e) => setTenantCfg((p) => ({ ...p, weeklyDigestDayOfWeek: e.target.value }))}
              >
                {DAYS_OF_WEEK.map((d) => <option key={d} value={d}>{d}</option>)}
              </select>
            </div>
            <div>
              <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Giờ (UTC+7)</label>
              <input
                type="number"
                min={0}
                max={23}
                className="input"
                value={tenantCfg.weeklyDigestHour}
                onChange={(e) => setTenantCfg((p) => ({ ...p, weeklyDigestHour: e.target.value }))}
              />
            </div>
            <div>
              <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Phút</label>
              <input
                type="number"
                min={0}
                max={59}
                className="input"
                value={tenantCfg.weeklyDigestMinute}
                onChange={(e) => setTenantCfg((p) => ({ ...p, weeklyDigestMinute: e.target.value }))}
              />
            </div>
          </div>

          <div style={{ marginBottom: 18 }}>
            <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Danh sách Email nhận (phân cách bằng dấu phẩy)</label>
            <input
              type="text"
              className="input"
              placeholder="ceo@company.vn, cskh-lead@company.vn"
              value={tenantCfg.weeklyDigestRecipientsText}
              onChange={(e) => setTenantCfg((p) => ({ ...p, weeklyDigestRecipientsText: e.target.value }))}
            />
          </div>

          <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10 }}>
            <button type="button" className="btn btn--secondary" onClick={handleTestWeeklyDigest}>
              <Mail size={14} /> Gửi thử Báo cáo Tuần
            </button>
            <button type="submit" className="btn btn--primary" disabled={savingTenant}>
              {savingTenant ? 'Đang lưu...' : 'Lưu Lịch Báo cáo'}
            </button>
          </div>
        </form>
      )}

      {activeTab === 'ai' && isAdmin && (
        <div style={{ background: '#fff', padding: 20, borderRadius: 8, border: '1px solid #e2e8f0', display: 'flex', flexDirection: 'column', gap: 18 }}>
          <div>
            <h2 style={{ fontSize: 15, fontWeight: 600, margin: '0 0 8px' }}>Active Learning — Dữ liệu Hiệu đính ViSoBERT v9</h2>
            <p style={{ fontSize: 13, color: '#64748b', margin: '0 0 12px' }}>
              Tổng hợp các mẫu đánh giá đã được nhân viên CSKH hiệu đính để tái huấn luyện mô hình.
            </p>
            {feedbackStats ? (
              <div style={{ display: 'flex', gap: 16, flexWrap: 'wrap', marginBottom: 12, fontSize: 13 }}>
                <span>Tổng mẫu: <strong>{feedbackStats.total_feedbacks ?? feedbackStats.totalFeedbacks ?? 0}</strong></span>
                <span>Chưa xuất: <strong>{feedbackStats.unexported_count ?? feedbackStats.unexportedCount ?? 0}</strong></span>
              </div>
            ) : (
              <div style={{ fontSize: 12.5, color: '#94a3b8', marginBottom: 12 }}>Chưa có dữ liệu thống kê hiệu đính.</div>
            )}
            <button type="button" className="btn btn--primary btn--sm" onClick={handleExportFeedback}>
              <Download size={14} /> Xuất JSONL Huấn luyện
            </button>
          </div>

          <div style={{ borderTop: '1px solid #e2e8f0', paddingTop: 16 }}>
            <h2 style={{ fontSize: 15, fontWeight: 600, margin: '0 0 8px' }}>Backfill Từ khóa Word Cloud</h2>
            <p style={{ fontSize: 13, color: '#64748b', margin: '0 0 12px' }}>
              Trích xuất bổ sung từ khóa từ các ReviewAspects đã phân tích trước đây trong CSDL.
            </p>
            <button type="button" className="btn btn--secondary btn--sm" onClick={handleBackfillKeywords} disabled={runningBackfill}>
              <RefreshCw size={14} /> {runningBackfill ? 'Đang xử lý...' : 'Backfill Từ khóa Word Cloud'}
            </button>
            {backfillResult && (
              <div style={{ marginTop: 10, fontSize: 12.5, color: '#15803d' }}>
                Đã xử lý {backfillResult.reviews_processed ?? backfillResult.reviewsProcessed ?? 0} đánh giá,
                thêm {backfillResult.keywords_added ?? backfillResult.keywordsAdded ?? 0} từ khóa.
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
