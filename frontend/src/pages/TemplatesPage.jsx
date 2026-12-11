import { useEffect, useState } from 'react';
import { Plus, Trash2, FileText, Zap, X, Pencil, AlertCircle } from 'lucide-react';
import responseService from '../services/responseService';
import storeService from '../services/storeService';
import './TemplatesPage.css';

const SENTIMENT_BADGES = {
  POS: 'badge--pos',
  NEU: 'badge--neu',
  NEG: 'badge--neg',
  MIXED: 'badge--mixed',
};

export const DEFAULT_MOCK_TEMPLATES = [
  {
    id: 'tpl-1',
    title: 'Cảm ơn Đánh Giá 5 Sao & Tặng Voucher 10%',
    contentTemplate: 'Dạ shop xin chào bạn {customer_name}! Cảm ơn bạn rất nhiều đã tin tưởng mua sản phẩm {product_name} tại {store_name}. Shop gửi tặng bạn mã giảm giá 10% HIGEN10 cho lần mua tiếp theo ạ!',
    targetRating: 5,
    targetSentiment: 'POS',
    targetAspect: 'Usability_Experience'
  },
  {
    id: 'tpl-2',
    title: 'Xin Lỗi & Hỗ Trợ Đổi Trả Khẩn Cấp (1-2 Sao)',
    contentTemplate: 'Dạ shop rất làm tiếc về trải nghiệm không hài lòng của bạn {customer_name} với sản phẩm {product_name}. Shop đã chuyển thông tin cho bộ phận CSKH gọi điện hỗ trợ bạn đổi mới 1-1 ngay ạ!',
    targetRating: 1,
    targetSentiment: 'NEG',
    targetAspect: 'Product_Defect'
  },
  {
    id: 'tpl-3',
    title: 'Phản Hồi Đánh Giá Trung Tính & Tiếp Thu Ý Kiến',
    contentTemplate: 'Dạ {store_name} chân thành cảm ơn bạn {customer_name} đã đánh giá sản phẩm {product_name}. Shop xin ghi nhận đóng góp của bạn để tiếp tục nâng cao chất lượng dịch vụ ạ!',
    targetRating: 3,
    targetSentiment: 'NEU',
    targetAspect: 'Material_BuildQuality'
  },
  {
    id: 'tpl-4',
    title: 'Khen Ngợi Tốc Độ Giao Hàng & Đóng Gói',
    contentTemplate: 'Dạ cảm ơn bạn {customer_name} đã khen ngợi dịch vụ đóng gói & giao hàng của {store_name}! Chúc bạn luôn có trải nghiệm tuyệt vời cùng {product_name} ạ!',
    targetRating: 5,
    targetSentiment: 'POS',
    targetAspect: 'Delivery_Speed'
  }
];

const ACTION_TYPE_OPTIONS = [
  { value: 'AUTO_REPLY_IMMEDIATELY', label: 'Tự động phản hồi ngay' },
  { value: 'AUTO_REPLY_DELAYED', label: 'Tự động phản hồi có độ trễ' },
  { value: 'DRAFT_FOR_REVIEW', label: 'Tạo nháp (Draft) chờ duyệt' },
  { value: 'CREATE_TICKET_ONLY', label: 'Chỉ tạo Ticket CSKH' },
];

const ACTION_TYPE_LABELS = Object.fromEntries(ACTION_TYPE_OPTIONS.map((o) => [o.value, o.label]));

const SENTIMENT_OPTIONS = ['POS', 'NEU', 'NEG', 'MIXED'];

const DEFAULT_MOCK_RULES = [
  {
    id: 'rule-1',
    ruleName: 'Tự động trả lời & Tặng Voucher cho Đánh giá 5 Sao (POS)',
    minRating: 5,
    maxRating: 5,
    applySentimentsJson: '["POS"]',
    actionType: 'AUTO_REPLY_IMMEDIATELY',
    delayMinutes: 0,
    isEnabled: true
  },
  {
    id: 'rule-2',
    ruleName: 'Tạo Ticket CSKH Xử lý Khẩn cho Đánh giá 1-2 Sao (NEG)',
    minRating: 1,
    maxRating: 2,
    applySentimentsJson: '["NEG"]',
    actionType: 'CREATE_TICKET_ONLY',
    delayMinutes: 0,
    autoCreateTicket: true,
    isEnabled: true
  },
  {
    id: 'rule-3',
    ruleName: 'Gợi ý Phản hồi AI ViSoBERT cho Đánh giá 3 Sao (NEU)',
    minRating: 3,
    maxRating: 3,
    applySentimentsJson: '["NEU","MIXED"]',
    actionType: 'DRAFT_FOR_REVIEW',
    delayMinutes: 0,
    useAiGenerative: true,
    isEnabled: false
  }
];

function mapTemplateDto(t) {
  return {
    ...t,
    storeId: t.storeId ?? t.store_id ?? '',
    storeName: t.storeName ?? t.store_name ?? '',
    title: t.title ?? '',
    contentTemplate: t.contentTemplate ?? t.content_template ?? '',
    targetRating: t.targetRating ?? t.target_rating ?? null,
    targetSentiment: t.targetSentiment ?? t.target_sentiment ?? null,
    targetAspect: t.targetAspect ?? t.target_aspect ?? null,
    isActive: t.isActive ?? t.is_active ?? true,
  };
}

function mapRuleDto(r) {
  return {
    ...r,
    storeId: r.storeId ?? r.store_id ?? '',
    storeName: r.storeName ?? r.store_name ?? '',
    ruleName: r.ruleName ?? r.rule_name ?? '',
    minRating: r.minRating ?? r.min_rating ?? 1,
    maxRating: r.maxRating ?? r.max_rating ?? 5,
    applySentimentsJson: r.applySentimentsJson ?? r.apply_sentiments_json ?? '[]',
    actionType: r.actionType ?? r.action_type ?? 'AUTO_REPLY_IMMEDIATELY',
    delayMinutes: r.delayMinutes ?? r.delay_minutes ?? 0,
    selectedTemplateId: r.selectedTemplateId ?? r.selected_template_id ?? '',
    selectedTemplateTitle: r.selectedTemplateTitle ?? r.selected_template_title ?? '',
    useAiGenerative: Boolean(r.useAiGenerative ?? r.use_ai_generative),
    autoCreateTicket: Boolean(r.autoCreateTicket ?? r.auto_create_ticket),
    isEnabled: r.isEnabled ?? r.is_enabled ?? true,
  };
}

function parseSentiments(jsonOrArray) {
  try {
    const arr = typeof jsonOrArray === 'string' ? JSON.parse(jsonOrArray || '[]') : (jsonOrArray || []);
    return Array.isArray(arr) ? arr : [];
  } catch {
    return [];
  }
}

const EMPTY_TEMPLATE = { storeId: '', title: '', contentTemplate: '', targetRating: '', targetSentiment: '', targetAspect: '' };
const EMPTY_RULE = {
  storeId: '',
  ruleName: '',
  minRating: 1,
  maxRating: 5,
  sentiments: ['POS'],
  actionType: 'AUTO_REPLY_IMMEDIATELY',
  delayMinutes: 5,
  selectedTemplateId: '',
  useAiGenerative: false,
  autoCreateTicket: false,
};

export default function TemplatesPage() {
  const [activeTab, setActiveTab] = useState('templates');
  const [templates, setTemplates] = useState([]);
  const [rules, setRules] = useState([]);
  const [storesList, setStoresList] = useState([]);
  const [loading, setLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState('');

  // Form states
  const [showTplModal, setShowTplModal] = useState(false);
  const [showRuleModal, setShowRuleModal] = useState(false);
  const [editingRuleId, setEditingRuleId] = useState(null);

  const [tplData, setTplData] = useState(EMPTY_TEMPLATE);
  const [ruleData, setRuleData] = useState(EMPTY_RULE);

  useEffect(() => {
    loadData();
  }, []);

  async function loadData() {
    try {
      setLoading(true);
      setErrorMessage('');
      const [tRes, rRes, sRes] = await Promise.all([
        responseService.getTemplates({ pageSize: 50 }),
        responseService.getRules({ pageSize: 50 }),
        storeService.getStores({ pageSize: 100 }).catch(() => null),
      ]);

      setTemplates(Array.isArray(tRes?.items) ? tRes.items.map(mapTemplateDto) : []);
      setRules(Array.isArray(rRes?.items) ? rRes.items.map(mapRuleDto) : []);

      const rawStores = sRes?.items || (Array.isArray(sRes) ? sRes : []);
      setStoresList(rawStores.map((s) => ({
        id: s.id,
        storeName: s.storeName ?? s.store_name ?? 'Gian hàng',
      })));
    } catch (err) {
      console.error(err);
      setErrorMessage('Không thể tải dữ liệu từ máy chủ, đang hiển thị dữ liệu ngoại tuyến: ' + (err?.message || 'Lỗi kết nối'));
      setTemplates(DEFAULT_MOCK_TEMPLATES);
      setRules(DEFAULT_MOCK_RULES);
    } finally {
      setLoading(false);
    }
  }

  async function handleCreateTemplate(e) {
    e.preventDefault();
    setErrorMessage('');
    try {
      const payload = {
        store_id: tplData.storeId || null,
        title: tplData.title.trim(),
        content_template: tplData.contentTemplate.trim(),
        target_rating: tplData.targetRating ? parseInt(tplData.targetRating, 10) : null,
        target_sentiment: tplData.targetSentiment || null,
        target_aspect: tplData.targetAspect?.trim() || null,
      };
      const created = await responseService.createTemplate(payload);
      setTemplates(prev => [mapTemplateDto(created), ...prev]);
      setShowTplModal(false);
      setTplData(EMPTY_TEMPLATE);
    } catch (err) {
      setErrorMessage('Lỗi tạo mẫu: ' + (err?.message || 'Dữ liệu không hợp lệ'));
    }
  }

  function openCreateRuleModal() {
    setEditingRuleId(null);
    setRuleData(EMPTY_RULE);
    setShowRuleModal(true);
  }

  function openEditRuleModal(rule) {
    setEditingRuleId(rule.id);
    setRuleData({
      storeId: rule.storeId || '',
      ruleName: rule.ruleName || '',
      minRating: rule.minRating ?? 1,
      maxRating: rule.maxRating ?? 5,
      sentiments: parseSentiments(rule.applySentimentsJson),
      actionType: rule.actionType || 'AUTO_REPLY_IMMEDIATELY',
      delayMinutes: rule.delayMinutes > 0 ? rule.delayMinutes : 5,
      selectedTemplateId: rule.selectedTemplateId || '',
      useAiGenerative: Boolean(rule.useAiGenerative),
      autoCreateTicket: Boolean(rule.autoCreateTicket),
    });
    setShowRuleModal(true);
  }

  function toggleRuleSentiment(sentiment) {
    setRuleData((prev) => {
      const exists = prev.sentiments.includes(sentiment);
      return {
        ...prev,
        sentiments: exists ? prev.sentiments.filter((s) => s !== sentiment) : [...prev.sentiments, sentiment],
      };
    });
  }

  async function handleSaveRule(e) {
    e.preventDefault();
    setErrorMessage('');
    try {
      const payload = {
        store_id: ruleData.storeId || null,
        rule_name: ruleData.ruleName.trim(),
        min_rating: parseInt(ruleData.minRating, 10),
        max_rating: parseInt(ruleData.maxRating, 10),
        apply_sentiments_json: JSON.stringify(ruleData.sentiments),
        action_type: ruleData.actionType,
        delay_minutes: ruleData.actionType === 'AUTO_REPLY_DELAYED' ? Math.max(1, parseInt(ruleData.delayMinutes, 10) || 1) : 0,
        selected_template_id: ruleData.selectedTemplateId || null,
        use_ai_generative: Boolean(ruleData.useAiGenerative),
        auto_create_ticket: Boolean(ruleData.autoCreateTicket),
      };

      if (editingRuleId) {
        const updated = await responseService.updateRule(editingRuleId, payload);
        setRules(prev => prev.map(r => r.id === editingRuleId ? mapRuleDto(updated) : r));
      } else {
        const created = await responseService.createRule(payload);
        setRules(prev => [mapRuleDto(created), ...prev]);
      }

      setShowRuleModal(false);
      setEditingRuleId(null);
      setRuleData(EMPTY_RULE);
    } catch (err) {
      setErrorMessage('Lỗi lưu quy tắc: ' + (err?.message || 'Dữ liệu không hợp lệ'));
    }
  }

  async function handleToggleRule(id) {
    setErrorMessage('');
    try {
      const res = await responseService.toggleRule(id);
      const nextEnabled = res?.is_enabled ?? res?.isEnabled;
      setRules(prev => prev.map(r => r.id === id ? { ...r, isEnabled: nextEnabled !== undefined ? nextEnabled : !r.isEnabled } : r));
    } catch (err) {
      setErrorMessage('Không thể đổi trạng thái quy tắc: ' + (err?.message || 'Lỗi máy chủ'));
    }
  }

  async function handleDeleteTemplate(id) {
    if (!confirm('Xóa mẫu phản hồi này?')) return;
    setErrorMessage('');
    try {
      await responseService.deleteTemplate(id);
      setTemplates(prev => prev.filter(t => t.id !== id));
    } catch (err) {
      setErrorMessage('Không thể xóa mẫu: ' + (err?.message || 'Lỗi máy chủ'));
    }
  }

  // Highlight template variables like {customer_name}
  function renderContent(text) {
    if (!text) return null;
    const parts = text.split(/(\{customer_name\}|\{product_name\}|\{store_name\})/g);
    return parts.map((part, i) => {
      if (part === '{customer_name}' || part === '{product_name}' || part === '{store_name}') {
        return <span key={i} className="template-var">{part}</span>;
      }
      return part;
    });
  }

  return (
    <div className="templates-page">
      {/* Header */}
      <div className="templates-page__header">
        <div>
          <h1 className="templates-page__title">Quản lý Mẫu Phản hồi & Quy tắc Tự động</h1>
          <p className="templates-page__subtitle">Cấu hình mẫu trả lời linh hoạt & quy tắc tự động kích hoạt bot phản hồi</p>
        </div>
        {activeTab === 'templates' ? (
          <button className="btn btn--primary" onClick={() => setShowTplModal(true)}>
            <Plus size={15} /> Tạo Mẫu Mới
          </button>
        ) : (
          <button className="btn btn--primary" onClick={openCreateRuleModal}>
            <Plus size={15} /> Tạo Quy Tắc Mới
          </button>
        )}
      </div>

      {errorMessage && (
        <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, padding: '10px 14px', marginBottom: 16, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AlertCircle size={16} />
            {errorMessage}
          </span>
          <button type="button" onClick={() => setErrorMessage('')} style={{ background: 'none', border: 'none', cursor: 'pointer', color: '#b91c1c' }}>
            <X size={14} />
          </button>
        </div>
      )}

      {/* Tabs */}
      <div className="templates-tabs">
        <button className={`templates-tab ${activeTab === 'templates' ? 'active' : ''}`} onClick={() => setActiveTab('templates')}>
          <FileText size={15} /> Mẫu Phản Hồi
          <span className="templates-tab__count">{templates.length}</span>
        </button>
        <button className={`templates-tab ${activeTab === 'rules' ? 'active' : ''}`} onClick={() => setActiveTab('rules')}>
          <Zap size={15} /> Quy Tắc Tự Động
          <span className="templates-tab__count">{rules.length}</span>
        </button>
      </div>

      {loading ? (
        <div className="empty-state">Đang tải cấu hình...</div>
      ) : activeTab === 'templates' ? (
        /* ── Templates Grid ── */
        templates.length === 0 ? (
          <div className="empty-state">
            <FileText size={36} />
            <p>Chưa có mẫu phản hồi nào.</p>
            <button className="btn btn--primary" onClick={() => setShowTplModal(true)}>
              <Plus size={14} /> Tạo mẫu đầu tiên
            </button>
          </div>
        ) : (
          <div className="templates-grid">
            {templates.map((t, idx) => (
              <div key={t.id} className="template-card" style={{ animationDelay: `${idx * 50}ms` }}>
                <div className="template-card__top">
                  <span className="template-card__title">{t.title}</span>
                  <button className="template-card__delete" onClick={() => handleDeleteTemplate(t.id)} title="Xóa mẫu">
                    <Trash2 size={14} />
                  </button>
                </div>

                <div className="template-card__tags">
                  {t.storeName && (
                    <span className="badge badge--muted">🏬 {t.storeName}</span>
                  )}
                  {t.targetRating && (
                    <span className="badge badge--neu">{'⭐'.repeat(t.targetRating)} {t.targetRating} sao</span>
                  )}
                  {t.targetSentiment && (
                    <span className={`badge ${SENTIMENT_BADGES[t.targetSentiment] || 'badge--muted'}`}>{t.targetSentiment}</span>
                  )}
                  {t.targetAspect && (
                    <span className="badge badge--info">{t.targetAspect}</span>
                  )}
                  {!t.targetRating && !t.targetSentiment && (
                    <span className="badge badge--muted">Tất cả đánh giá</span>
                  )}
                </div>

                <div className="template-card__content">{renderContent(t.contentTemplate)}</div>
              </div>
            ))}
          </div>
        )
      ) : (
        /* ── Rules Table ── */
        rules.length === 0 ? (
          <div className="empty-state">
            <Zap size={36} />
            <p>Chưa có quy tắc tự động nào.</p>
          </div>
        ) : (
          <div className="rules-table-wrapper">
            <table className="rules-table">
              <thead>
                <tr>
                  <th>Tên Quy Tắc</th>
                  <th>Gian hàng & Mẫu</th>
                  <th>Khoảng Rating</th>
                  <th>Cảm xúc áp dụng</th>
                  <th>Hành Động</th>
                  <th>Trạng Thái</th>
                  <th style={{ textAlign: 'right' }}>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {rules.map((r) => {
                  const sentiments = parseSentiments(r.applySentimentsJson);
                  return (
                    <tr key={r.id}>
                      <td>
                        <div className="rules-table__name">{r.ruleName}</div>
                        <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', marginTop: 4 }}>
                          {r.useAiGenerative && <span className="badge badge--info" style={{ fontSize: 10 }}>AI Generative</span>}
                          {r.autoCreateTicket && <span className="badge badge--neg" style={{ fontSize: 10 }}>Auto Ticket</span>}
                        </div>
                      </td>
                      <td style={{ fontSize: 12, color: 'var(--surface-600)' }}>
                        <div>{r.storeName || 'Tất cả gian hàng'}</div>
                        {r.selectedTemplateTitle && (
                          <div style={{ fontSize: 11, color: 'var(--brand-600)' }}>Mẫu: {r.selectedTemplateTitle}</div>
                        )}
                      </td>
                      <td>
                        <div className="rules-table__rating">
                          {'⭐'.repeat(r.minRating || 1)} – {'⭐'.repeat(r.maxRating || 5)}
                        </div>
                      </td>
                      <td>
                        <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                          {sentiments.map((s) => (
                            <span key={s} className={`badge ${SENTIMENT_BADGES[s] || 'badge--muted'}`}>{s}</span>
                          ))}
                          {sentiments.length === 0 && <span className="badge badge--muted">Tất cả</span>}
                        </div>
                      </td>
                      <td>
                        <span className="badge badge--info">{ACTION_TYPE_LABELS[r.actionType] || r.actionType}</span>
                        {r.delayMinutes > 0 && (
                          <span style={{ fontSize: 11, color: 'var(--surface-400)', marginLeft: 6 }}>({r.delayMinutes} phút)</span>
                        )}
                      </td>
                      <td>
                        <span className={`badge ${r.isEnabled ? 'badge--pos' : 'badge--muted'}`}>
                          {r.isEnabled ? 'Đang hoạt động' : 'Đã tắt'}
                        </span>
                      </td>
                      <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                        <button
                          type="button"
                          className="btn btn--secondary btn--sm"
                          style={{ marginRight: 8 }}
                          onClick={() => openEditRuleModal(r)}
                          title="Chỉnh sửa quy tắc"
                        >
                          <Pencil size={12} /> Sửa
                        </button>
                        <button className={`toggle-switch ${r.isEnabled ? 'active' : ''}`} onClick={() => handleToggleRule(r.id)} />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )
      )}

      {/* Modal: Create Template */}
      {showTplModal && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setShowTplModal(false)}>
          <div className="modal-content animate-scale-in">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 20 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700, color: 'var(--surface-900)' }}>
                <FileText size={18} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8 }} />
                Tạo Mẫu Phản hồi Mới
              </h3>
              <button className="review-detail__close" onClick={() => setShowTplModal(false)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: 'var(--surface-400)', padding: 4 }}>
                <X size={18} />
              </button>
            </div>

            <form onSubmit={handleCreateTemplate}>
              <div className="tpl-form__group">
                <label className="tpl-form__label">Áp dụng cho gian hàng</label>
                <select className="input" value={tplData.storeId} onChange={(e) => setTplData({ ...tplData, storeId: e.target.value })}>
                  <option value="">Tất cả gian hàng</option>
                  {storesList.map((s) => (
                    <option key={s.id} value={s.id}>{s.storeName}</option>
                  ))}
                </select>
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Tiêu đề mẫu</label>
                <input className="input" type="text" required value={tplData.title} onChange={(e) => setTplData({ ...tplData, title: e.target.value })} placeholder="Ví dụ: Cảm ơn đánh giá 5 sao" />
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Nội dung mẫu phản hồi</label>
                <textarea className="input" rows={5} required value={tplData.contentTemplate} onChange={(e) => setTplData({ ...tplData, contentTemplate: e.target.value })} placeholder="Xin chào {customer_name}, cảm ơn bạn đã đánh giá sản phẩm {product_name}..." style={{ resize: 'vertical' }} />
                <span className="tpl-form__hint">Hỗ trợ biến: {'{customer_name}'}, {'{product_name}'}, {'{store_name}'}</span>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                <div className="tpl-form__group">
                  <label className="tpl-form__label">Rating mục tiêu</label>
                  <select className="input" value={tplData.targetRating} onChange={(e) => setTplData({ ...tplData, targetRating: e.target.value })}>
                    <option value="">Tất cả rating</option>
                    <option value="5">5 sao ⭐⭐⭐⭐⭐</option>
                    <option value="4">4 sao ⭐⭐⭐⭐</option>
                    <option value="3">3 sao ⭐⭐⭐</option>
                    <option value="2">2 sao ⭐⭐</option>
                    <option value="1">1 sao ⭐</option>
                  </select>
                </div>
                <div className="tpl-form__group">
                  <label className="tpl-form__label">Sentiment mục tiêu</label>
                  <select className="input" value={tplData.targetSentiment} onChange={(e) => setTplData({ ...tplData, targetSentiment: e.target.value })}>
                    <option value="">Tất cả sentiment</option>
                    <option value="POS">Tích cực (POS)</option>
                    <option value="NEU">Trung tính (NEU)</option>
                    <option value="NEG">Tiêu cực (NEG)</option>
                    <option value="MIXED">Hỗn hợp (MIXED)</option>
                  </select>
                </div>
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Khía cạnh mục tiêu (tùy chọn)</label>
                <input
                  className="input"
                  type="text"
                  value={tplData.targetAspect}
                  onChange={(e) => setTplData({ ...tplData, targetAspect: e.target.value })}
                  placeholder="Ví dụ: Product_Defect, Delivery_Speed..."
                />
              </div>

              <div className="tpl-form__actions">
                <button type="button" className="btn btn--secondary" onClick={() => setShowTplModal(false)}>Hủy</button>
                <button type="submit" className="btn btn--primary">
                  <Plus size={14} /> Lưu mẫu
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Modal: Create / Edit Rule */}
      {showRuleModal && (
        <div className="modal-overlay" onClick={(e) => e.target === e.currentTarget && setShowRuleModal(false)}>
          <div className="modal-content animate-scale-in">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 20 }}>
              <h3 style={{ margin: 0, fontSize: 17, fontWeight: 700, color: 'var(--surface-900)' }}>
                <Zap size={18} style={{ display: 'inline', verticalAlign: 'text-bottom', marginRight: 8, color: 'var(--brand-600)' }} />
                {editingRuleId ? 'Chỉnh Sửa Quy Tắc Tự Động' : 'Tạo Quy Tắc Tự Động Mới'}
              </h3>
              <button className="review-detail__close" onClick={() => setShowRuleModal(false)} style={{ background: 'none', border: 'none', cursor: 'pointer', color: 'var(--surface-400)', padding: 4 }}>
                <X size={18} />
              </button>
            </div>

            <form onSubmit={handleSaveRule}>
              <div className="tpl-form__group">
                <label className="tpl-form__label">Tên quy tắc</label>
                <input className="input" type="text" required value={ruleData.ruleName} onChange={(e) => setRuleData({ ...ruleData, ruleName: e.target.value })} placeholder="Ví dụ: Tự động trả lời 5 sao kèm voucher" />
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Áp dụng cho gian hàng</label>
                <select className="input" value={ruleData.storeId} onChange={(e) => setRuleData({ ...ruleData, storeId: e.target.value })}>
                  <option value="">Tất cả gian hàng</option>
                  {storesList.map((s) => (
                    <option key={s.id} value={s.id}>{s.storeName}</option>
                  ))}
                </select>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                <div className="tpl-form__group">
                  <label className="tpl-form__label">Min Rating</label>
                  <select className="input" value={ruleData.minRating} onChange={(e) => setRuleData({ ...ruleData, minRating: e.target.value })}>
                    <option value="1">1 sao ⭐</option>
                    <option value="2">2 sao ⭐⭐</option>
                    <option value="3">3 sao ⭐⭐⭐</option>
                    <option value="4">4 sao ⭐⭐⭐⭐</option>
                    <option value="5">5 sao ⭐⭐⭐⭐⭐</option>
                  </select>
                </div>
                <div className="tpl-form__group">
                  <label className="tpl-form__label">Max Rating</label>
                  <select className="input" value={ruleData.maxRating} onChange={(e) => setRuleData({ ...ruleData, maxRating: e.target.value })}>
                    <option value="1">1 sao ⭐</option>
                    <option value="2">2 sao ⭐⭐</option>
                    <option value="3">3 sao ⭐⭐⭐</option>
                    <option value="4">4 sao ⭐⭐⭐⭐</option>
                    <option value="5">5 sao ⭐⭐⭐⭐⭐</option>
                  </select>
                </div>
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Cảm xúc áp dụng (chọn nhiều)</label>
                <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', padding: '6px 0' }}>
                  {SENTIMENT_OPTIONS.map((sent) => (
                    <label key={sent} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 13, cursor: 'pointer' }}>
                      <input
                        type="checkbox"
                        checked={ruleData.sentiments.includes(sent)}
                        onChange={() => toggleRuleSentiment(sent)}
                      />
                      <span className={`badge ${SENTIMENT_BADGES[sent]}`}>{sent}</span>
                    </label>
                  ))}
                </div>
              </div>

              <div className="tpl-form__group">
                <label className="tpl-form__label">Hành động tự động</label>
                <select className="input" value={ruleData.actionType} onChange={(e) => setRuleData({ ...ruleData, actionType: e.target.value })}>
                  {ACTION_TYPE_OPTIONS.map((opt) => (
                    <option key={opt.value} value={opt.value}>{opt.label} ({opt.value})</option>
                  ))}
                </select>
              </div>

              {ruleData.actionType === 'AUTO_REPLY_DELAYED' && (
                <div className="tpl-form__group">
                  <label className="tpl-form__label">Thời gian hoãn (Phút, tối thiểu 1)</label>
                  <input
                    className="input"
                    type="number"
                    min="1"
                    required
                    value={ruleData.delayMinutes}
                    onChange={(e) => setRuleData({ ...ruleData, delayMinutes: e.target.value })}
                  />
                </div>
              )}

              <div className="tpl-form__group">
                <label className="tpl-form__label">Mẫu phản hồi gắn kèm (tùy chọn)</label>
                <select className="input" value={ruleData.selectedTemplateId} onChange={(e) => setRuleData({ ...ruleData, selectedTemplateId: e.target.value })}>
                  <option value="">-- Không chọn mẫu cố định --</option>
                  {templates.map((t) => (
                    <option key={t.id} value={t.id}>{t.title}</option>
                  ))}
                </select>
              </div>

              <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginBottom: 16 }}>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 13, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={ruleData.useAiGenerative}
                    onChange={(e) => setRuleData({ ...ruleData, useAiGenerative: e.target.checked })}
                  />
                  Dùng phản hồi gợi ý AI ViSoBERT khi không có mẫu
                </label>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 13, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={ruleData.autoCreateTicket}
                    onChange={(e) => setRuleData({ ...ruleData, autoCreateTicket: e.target.checked })}
                  />
                  Tự động tạo Ticket CSKH cho đánh giá tiêu cực
                </label>
              </div>

              <div className="tpl-form__actions">
                <button type="button" className="btn btn--secondary" onClick={() => setShowRuleModal(false)}>Hủy</button>
                <button type="submit" className="btn btn--primary">
                  <Zap size={14} /> {editingRuleId ? 'Cập nhật quy tắc' : 'Lưu quy tắc'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}

