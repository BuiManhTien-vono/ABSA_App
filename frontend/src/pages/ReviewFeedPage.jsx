import { useEffect, useState, useMemo } from 'react';
import { useSearchParams } from 'react-router-dom';
import {
  MessageSquare, Search, X, Sparkles, Brain,
  Lightbulb, AlertTriangle, ChevronLeft, ChevronRight,
  Send, Eye, RefreshCw, Zap, Package, CheckCircle2, Wand2
} from 'lucide-react';
import reviewService from '../services/reviewService';
import responseService from '../services/responseService';
import storeService from '../services/storeService';
import inferenceService from '../services/inferenceService';
import { useAppQuery, useAppQueryClient } from '../lib/queryClient';
import { useGlobalFilter } from '../context/GlobalFilterContext';
import PlatformStoreFilter, { PlatformBadge, normalizePlatformStore } from '../components/common/PlatformStoreFilter';
import './ReviewFeedPage.css';

const SENTIMENT_MAP = {
  POS: { label: 'Tích cực', cls: 'badge--pos' },
  NEU: { label: 'Trung tính', cls: 'badge--neu' },
  NEG: { label: 'Tiêu cực', cls: 'badge--neg' },
  MIXED: { label: 'Hỗn hợp', cls: 'badge--mixed' },
};

const STATUS_MAP = {
  PENDING: { label: 'Chờ xử lý', cls: 'badge--neu' },
  REPLIED: { label: 'Đã phản hồi', cls: 'badge--pos' },
  SKIPPED: { label: 'Bỏ qua', cls: 'badge--muted' },
  FAILED: { label: 'Thất bại', cls: 'badge--neg' },
};

function StarRating({ rating = 5 }) {
  return (
    <div className="review-card__stars">
      {[1, 2, 3, 4, 5].map((i) => (
        <span key={i} className={`review-card__star ${i <= rating ? '' : 'review-card__star--empty'}`}>★</span>
      ))}
    </div>
  );
}

export default function ReviewFeedPage() {
  const queryClient = useAppQueryClient();
  const [mutationError, setMutationError] = useState('');
  const [seeding, setSeeding] = useState(false);
  const [selectedReview, setSelectedReview] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [responseText, setResponseText] = useState('');
  const [sendingResponse, setSendingResponse] = useState(false);
  const [generatingAiReply, setGeneratingAiReply] = useState(false);
  const [showFeedbackForm, setShowFeedbackForm] = useState(false);
  const [correctedOverall, setCorrectedOverall] = useState('NEU');
  const [feedbackNotes, setFeedbackNotes] = useState('');
  const [submittingFeedback, setSubmittingFeedback] = useState(false);
  const [feedbackMessage, setFeedbackMessage] = useState('');
  const [approvingId, setApprovingId] = useState(null);
  const [responseHistory, setResponseHistory] = useState([]);

  // Stores list for multi-shop filtering
  const { activePlatformCodes, isWithinPeriod } = useGlobalFilter();
  const [searchParams] = useSearchParams();
  const [selectedPlatform, setSelectedPlatform] = useState('ALL');
  const [storeId, setStoreId] = useState(() => searchParams.get('storeId') || '');

  // Filters
  const [rating, setRating] = useState('');
  const [sentiment, setSentiment] = useState(() => searchParams.get('sentiment') || '');
  const [includeMixed, setIncludeMixed] = useState(() => searchParams.get('includeMixed') === 'true');
  const [status, setStatus] = useState('');
  const [search, setSearch] = useState(() => searchParams.get('keyword') || searchParams.get('search') || '');
  const [page, setPage] = useState(1);

  useEffect(() => {
    const kw = searchParams.get('keyword') ?? searchParams.get('search');
    const sent = searchParams.get('sentiment');
    const sid = searchParams.get('storeId');
    const incMixed = searchParams.get('includeMixed');
    if (kw !== null) setSearch(kw);
    if (sent !== null) setSentiment(sent);
    if (sid !== null) setStoreId(sid);
    if (incMixed !== null) setIncludeMixed(incMixed === 'true');
  }, [searchParams]);

  // Product filter state
  const [selectedProductName, setSelectedProductName] = useState('');

  const storesQuery = useAppQuery({
    queryKey: ['stores'],
    queryFn: () => storeService.getStores({ pageSize: 100 }),
  });

  const templatesQuery = useAppQuery({
    queryKey: ['templates'],
    queryFn: () => responseService.getTemplates({ pageSize: 50 }).catch(() => ({ items: [] })),
  });

  const reviewsQuery = useAppQuery({
    queryKey: ['reviews', { storeId, rating, sentiment, includeMixed, status, search }],
    queryFn: async () => {
      const baseParams = {
        pageSize: 100,
        storeId: storeId || undefined,
        rating: rating ? parseInt(rating, 10) : undefined,
        sentiment: sentiment || undefined,
        includeMixed: sentiment === 'NEG' && includeMixed ? 'true' : undefined,
        status: status || undefined,
        search: search || undefined,
      };
      const firstRes = await reviewService.getReviews({ ...baseParams, page: 1 });
      const rawItems = [...(firstRes?.items || [])];

      const totalCount = firstRes?.totalCount ?? firstRes?.total_count ?? rawItems.length;
      const totalPages = Math.min(30, Math.ceil(totalCount / 100));
      if (totalPages > 1) {
        const extraRequests = [];
        for (let p = 2; p <= totalPages; p++) {
          extraRequests.push(reviewService.getReviews({ ...baseParams, page: p }));
        }
        const extraResponses = await Promise.all(extraRequests);
        extraResponses.forEach((r) => {
          if (r?.items?.length) rawItems.push(...r.items);
        });
      }
      return rawItems.map(normalizeReviewDto);
    },
  });

  const storesList = useMemo(
    () => (storesQuery.data?.items || [])
      .map(normalizePlatformStore)
      .filter((s) => !s.platformCode || activePlatformCodes.has(s.platformCode)),
    [storesQuery.data, activePlatformCodes]
  );

  const activeStoreIds = useMemo(
    () => new Set(storesList.map((s) => s.id)),
    [storesList]
  );
  const activeStoreNames = useMemo(
    () => new Set(storesList.map((s) => s.storeName)),
    [storesList]
  );

  const platformStores = useMemo(() => {
    if (selectedPlatform === 'ALL') return null;
    const matched = storesList.filter((s) => (s.platformCode || 'OTHER') === selectedPlatform);
    return {
      ids: new Set(matched.map((s) => s.id)),
      names: new Set(matched.map((s) => s.storeName)),
    };
  }, [storesList, selectedPlatform]);

  const responseTemplates = useMemo(() => {
    const raw = Array.isArray(templatesQuery.data?.items) ? templatesQuery.data.items : [];
    return raw.map((t) => ({
      ...t,
      targetRating: t.targetRating ?? t.target_rating ?? null,
      targetSentiment: t.targetSentiment ?? t.target_sentiment ?? null,
      contentTemplate: t.contentTemplate ?? t.content_template ?? '',
    }));
  }, [templatesQuery.data]);

  const allReviews = useMemo(() => {
    const raw = (reviewsQuery.data ?? []).filter((r) => {
      const sid = r.storeId ?? r.store_id;
      const sname = r.storeName ?? r.store_name;
      if (storesList.length === 0 && activePlatformCodes.size === 0) return false;
      if (storesList.length > 0) {
        const inActive = sid ? activeStoreIds.has(sid) : (!sname || activeStoreNames.has(sname));
        if (!inActive) return false;
      }
      return isWithinPeriod(r.reviewCreatedAt ?? r.review_created_at ?? r.reviewedAt ?? r.createdAt);
    });
    if (!platformStores || storeId) return raw;
    return raw.filter((r) => {
      const sid = r.storeId ?? r.store_id;
      return sid ? platformStores.ids.has(sid) : platformStores.names.has(r.storeName ?? r.store_name);
    });
  }, [reviewsQuery.data, storesList.length, activeStoreIds, activeStoreNames, activePlatformCodes.size, isWithinPeriod, platformStores, storeId]);
  const loading = reviewsQuery.isLoading;
  const loadError = mutationError || (reviewsQuery.error ? (reviewsQuery.error?.message || 'Không thể tải danh sách đánh giá từ máy chủ.') : '');

  async function loadReviews() {
    setMutationError('');
    await queryClient.invalidateQueries({ queryKey: ['reviews'] });
    queryClient.invalidateQueries({ queryKey: ['dashboard'] });
  }

  async function handleSeedMockData() {
    try {
      setSeeding(true);
      setMutationError('');
      await storeService.seedSampleCatalog({ productCount: 5, reviewsPerProduct: 20, publishEvents: true });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['stores'] }),
        queryClient.invalidateQueries({ queryKey: ['reviews'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
    } catch (err) {
      setMutationError('Không thể khởi tạo dữ liệu mẫu: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setSeeding(false);
    }
  }

  function normalizeReviewDto(r) {
    if (!r) return null;
    const rawAi = r.aiAnalysis ?? r.ai_analysis ?? null;
    const normalizedAi = rawAi ? {
      overallSentiment: rawAi.overallSentiment ?? rawAi.overall_sentiment ?? r.overallSentiment ?? r.overall_sentiment,
      customerInsight: rawAi.customerInsight ?? rawAi.customer_insight ?? '',
      rootCause: rawAi.rootCause ?? rawAi.root_cause ?? '',
      businessRecommendation: rawAi.businessRecommendation ?? rawAi.business_recommendation ?? '',
      suggestedSellerResponse: rawAi.suggestedSellerResponse ?? rawAi.suggested_seller_response ?? '',
    } : null;

    const normalizedAspects = Array.isArray(r.aspects)
      ? r.aspects.map((a) => ({
        ...a,
        macroCategory: a.macroCategory ?? a.macro_category ?? '',
        microAspect: a.microAspect ?? a.micro_aspect ?? '',
        sentiment: a.sentiment ?? 'NEU',
        sentimentScore: a.sentimentScore ?? a.sentiment_score ?? null,
      }))
      : [];

    return {
      ...r,
      platformReviewId: r.platformReviewId ?? r.platform_review_id,
      commentText: r.commentText ?? r.comment_text ?? '',
      reviewCreatedAt: r.reviewCreatedAt ?? r.review_created_at,
      overallSentiment: r.overallSentiment ?? r.overall_sentiment ?? null,
      sentimentScore: r.sentimentScore ?? r.sentiment_score ?? null,
      customerName: r.customerName ?? r.customer_name ?? 'Khách hàng',
      storeName: r.storeName ?? r.store_name ?? 'Gian hàng',
      productName: r.productName ?? r.product_name ?? '',
      aiAnalysis: normalizedAi,
      aspects: normalizedAspects,
    };
  }

  function normalizeResponseHistory(list) {
    return (Array.isArray(list) ? list : []).map((h) => ({
      ...h,
      responseText: h.responseText ?? h.response_text ?? '',
      responseType: h.responseType ?? h.response_type ?? 'MANUAL',
      status: h.status ?? 'SENT',
      approvedByName: h.respondedByName ?? h.responded_by_name ?? h.approvedByName ?? h.approved_by_name ?? null,
      scheduledSendAt: h.scheduledSendAt ?? h.scheduled_send_at ?? null,
      sentAt: h.respondedAt ?? h.responded_at ?? h.sentAt ?? h.sent_at ?? null,
      createdAt: h.respondedAt ?? h.responded_at ?? h.createdAt ?? h.created_at ?? null,
    }));
  }

  async function handleOpenDetail(rItem) {
    const id = typeof rItem === 'object' ? rItem.id : rItem;
    const target = typeof rItem === 'object' ? rItem : allReviews.find(r => r.id === id);
    const isMockId = typeof id === 'string' && /^(mock-|lzd-|shopee-|spe-|tts-)/.test(id);

    try {
      setDetailLoading(true);
      const [detail, history] = await Promise.all([
        isMockId ? Promise.resolve(null) : reviewService.getReviewById(id).catch(() => null),
        isMockId ? Promise.resolve([]) : responseService.getResponseHistory(id).catch(() => []),
      ]);

      const finalDetail = normalizeReviewDto(detail || target);
      setSelectedReview(finalDetail);
      setShowFeedbackForm(false);
      setFeedbackMessage('');
      setFeedbackNotes('');
      setCorrectedOverall(finalDetail?.aiAnalysis?.overallSentiment || finalDetail?.overallSentiment || 'NEU');
      setResponseHistory(normalizeResponseHistory(history));

      let autoResponse = finalDetail?.aiAnalysis?.suggestedSellerResponse || '';

      if (responseTemplates.length > 0 && finalDetail) {
        let matchedTpl = responseTemplates.find(t =>
          (t.targetRating == null || t.targetRating === finalDetail.rating) &&
          (t.targetSentiment == null || t.targetSentiment === finalDetail.overallSentiment)
        );

        if (!matchedTpl) matchedTpl = responseTemplates.find(t => t.targetRating === finalDetail.rating);
        if (!matchedTpl) matchedTpl = responseTemplates.find(t => t.targetSentiment === finalDetail.overallSentiment);

        if (matchedTpl && matchedTpl.contentTemplate) {
          autoResponse = matchedTpl.contentTemplate
            .replace(/\{customer_name\}/g, getCustomerName(finalDetail))
            .replace(/\{product_name\}/g, finalDetail.productName || 'sản phẩm')
            .replace(/\{store_name\}/g, getStoreName(finalDetail));
        }
      }

      setResponseText(autoResponse);
    } catch {
      if (target) {
        const normalized = normalizeReviewDto(target);
        setSelectedReview(normalized);
        setResponseHistory([]);
        setResponseText(normalized?.aiAnalysis?.suggestedSellerResponse || '');
      }
    } finally {
      setDetailLoading(false);
    }
  }

  async function handleApproveDraft(responseId) {
    if (!selectedReview) return;
    try {
      setApprovingId(responseId);
      await responseService.approveResponse(responseId);
      alert('Đã duyệt và gửi phản hồi nháp thành công!');
      await handleOpenDetail(selectedReview);
      loadReviews();
    } catch (err) {
      alert('Duyệt bản nháp thất bại: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setApprovingId(null);
    }
  }

  async function handleSendResponse(e) {
    e.preventDefault();
    if (!responseText.trim() || !selectedReview) return;

    try {
      setSendingResponse(true);
      await responseService.sendResponse(selectedReview.id, responseText);
      alert('Gửi phản hồi thành công!');
      handleOpenDetail(selectedReview);
      loadReviews();
    } catch (err) {
      alert('Gửi phản hồi thất bại: ' + err.message);
    } finally {
      setSendingResponse(false);
    }
  }

  async function handleGenerateAiReply() {
    if (!selectedReview) return;
    try {
      setGeneratingAiReply(true);
      const res = await inferenceService.generateReply({
        text: selectedReview.commentText,
        rating: selectedReview.rating,
        customer_name: getCustomerName(selectedReview),
        product_name: selectedReview.productName || undefined,
      });
      const suggested = res?.insight?.suggested_seller_response
        ?? res?.insight?.suggestedSellerResponse
        ?? res?.suggested_seller_response
        ?? '';
      if (suggested) {
        setResponseText(suggested);
      } else {
        alert('AI chưa tạo được gợi ý cho bình luận này.');
      }
    } catch (err) {
      alert('Không thể tạo gợi ý AI: ' + (err?.message || 'Lỗi máy chủ'));
    } finally {
      setGeneratingAiReply(false);
    }
  }

  async function handleSubmitLabelFeedback(e) {
    e.preventDefault();
    if (!selectedReview) return;
    try {
      setSubmittingFeedback(true);
      setFeedbackMessage('');
      const correctedAspects = (selectedReview.aspects || []).map((a) => ({
        macro: a.macroCategory || 'OTHERS',
        micro: a.microAspect,
        sentiment: a.sentiment || 'NEU',
      }));
      await inferenceService.submitFeedback({
        review_id: selectedReview.id,
        review_text: selectedReview.commentText,
        predicted_overall: selectedReview.aiAnalysis?.overallSentiment || selectedReview.overallSentiment || null,
        corrected_overall: correctedOverall,
        corrected_aspects: correctedAspects,
        notes: feedbackNotes.trim() || null,
      });
      setFeedbackMessage('Đã lưu nhãn hiệu đính phục vụ Active Learning!');
      setShowFeedbackForm(false);
    } catch (err) {
      alert('Lưu hiệu đính thất bại: ' + (err?.message || 'Dữ liệu không hợp lệ'));
    } finally {
      setSubmittingFeedback(false);
    }
  }

  // Extract products list for the current reviews list in a single O(N) pass
  const productsList = useMemo(() => {
    const map = new Map();
    for (let i = 0; i < allReviews.length; i++) {
      const r = allReviews[i];
      if (!r.productName) continue;
      let entry = map.get(r.productName);
      if (!entry) {
        entry = { name: r.productName, count: 0, pos: 0, neu: 0, neg: 0 };
        map.set(r.productName, entry);
      }
      entry.count++;
      if (r.overallSentiment === 'POS') entry.pos++;
      else if (r.overallSentiment === 'NEU') entry.neu++;
      else if (r.overallSentiment === 'NEG') entry.neg++;
    }

    const result = [];
    for (const entry of map.values()) {
      entry.healthScore = Math.round((entry.pos / Math.max(entry.count, 1)) * 100);
      result.push(entry);
    }
    return result.sort((a, b) => b.count - a.count).slice(0, 16);
  }, [allReviews]);

  // Filtered reviews by product
  const filteredReviews = useMemo(() => {
    if (!selectedProductName) return allReviews;
    return allReviews.filter(r => r.productName === selectedProductName);
  }, [allReviews, selectedProductName]);

  // Active product metadata
  const selectedProductMeta = useMemo(() => {
    if (!selectedProductName) return null;
    return productsList.find(p => p.name === selectedProductName) || null;
  }, [productsList, selectedProductName]);

  // Pagination calculation
  const PAGE_SIZE = 12;
  const totalCount = filteredReviews.length;
  const totalPages = Math.ceil(totalCount / PAGE_SIZE) || 1;

  const displayedReviews = useMemo(() => {
    const safePage = Math.min(Math.max(1, page), totalPages);
    const start = (safePage - 1) * PAGE_SIZE;
    return filteredReviews.slice(start, start + PAGE_SIZE);
  }, [filteredReviews, page, totalPages]);

  const sentimentInfo = (s) => SENTIMENT_MAP[s] || SENTIMENT_MAP.NEU;
  const statusInfo = (s) => STATUS_MAP[s] || STATUS_MAP.PENDING;
  const getCustomerName = (r) => r?.customerName || r?.customer_name || r?.customer?.displayName || r?.customer?.name || r?.customerDisplayName || 'Khách hàng';
  const getStoreName = (r) => r?.storeName || r?.store_name || r?.store?.storeName || r?.store?.name || 'Gian hàng';
  const getPlatformCode = (r) => {
    const direct = r?.platformCode || r?.platform_code;
    if (direct) return direct;
    const sid = r?.storeId ?? r?.store_id;
    const sname = getStoreName(r);
    const match = storesList.find((s) => (sid && s.id === sid) || s.storeName === sname);
    return match?.platformCode || '';
  };

  return (
    <div className="review-feed">
      {/* ── Left Panel: Review List ── */}
      <div className="review-feed__list">
        <div className="review-feed__header">
          <h1 className="review-feed__title">Luồng Đánh Giá & AI Phân Tích</h1>
          <p className="review-feed__subtitle">
            {totalCount > 0 ? `${totalCount} đánh giá` : 'Theo dõi tất cả đánh giá từ các sàn'} · ViSoBERT ABSA Engine
          </p>
        </div>

        {loadError && (
          <div role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, padding: '10px 14px', marginBottom: 14, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 13 }}>
            <span>{loadError}</span>
            <button type="button" onClick={loadReviews} style={{ padding: '5px 12px', borderRadius: 6, border: '1px solid #fca5a5', background: '#fff', color: '#b91c1c', fontWeight: 600, cursor: 'pointer' }}>
              Thử lại
            </button>
          </div>
        )}

        <PlatformStoreFilter
          stores={storesList}
          selectedPlatform={selectedPlatform}
          selectedStoreId={storeId}
          onPlatformChange={(p) => { setSelectedPlatform(p); setSelectedProductName(''); setPage(1); }}
          onStoreChange={(id) => { setStoreId(id); setSelectedProductName(''); setPage(1); }}
          label="Lọc đánh giá theo Sàn TMĐT và Gian hàng"
        />

        {/* Filter Bar Level 1 */}
        <div className="review-feed__filters">
          <select className="review-feed__filter-select" value={rating} onChange={(e) => { setRating(e.target.value); setPage(1); }}>
            <option value="">Tất cả Rating</option>
            <option value="5">⭐⭐⭐⭐⭐ 5 sao</option>
            <option value="4">⭐⭐⭐⭐ 4 sao</option>
            <option value="3">⭐⭐⭐ 3 sao</option>
            <option value="2">⭐⭐ 2 sao</option>
            <option value="1">⭐ 1 sao</option>
          </select>

          <select className="review-feed__filter-select" value={sentiment} onChange={(e) => { setSentiment(e.target.value); setPage(1); }}>
            <option value="">Tất cả Cảm xúc</option>
            <option value="POS">Tích cực (POS)</option>
            <option value="NEU">Trung tính (NEU)</option>
            <option value="NEG">Tiêu cực (NEG)</option>
            <option value="MIXED">Hỗn hợp (MIXED)</option>
          </select>

          {sentiment === 'NEG' && (
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12, color: 'var(--surface-700)', cursor: 'pointer', padding: '0 6px' }}>
              <input
                type="checkbox"
                checked={includeMixed}
                onChange={(e) => { setIncludeMixed(e.target.checked); setPage(1); }}
              />
              Bao gồm MIXED
            </label>
          )}

          <select className="review-feed__filter-select" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}>
            <option value="">Tất cả Trạng thái</option>
            <option value="PENDING">Chờ xử lý</option>
            <option value="REPLIED">Đã phản hồi</option>
            <option value="SKIPPED">Bỏ qua</option>
          </select>

          <div className="review-feed__search">
            <Search size={14} className="review-feed__search-icon" />
            <input
              type="text"
              className="review-feed__search-input"
              placeholder="Tìm kiếm đánh giá..."
              value={search}
              onChange={(e) => { setSearch(e.target.value); setPage(1); }}
            />
          </div>
        </div>

        {/* Level 2: Product Selector Bar */}
        {productsList.length > 0 && (
          <div className="product-pills-bar">
            <span className="product-pills-label">
              <Package size={13} /> Sản phẩm:
            </span>
            <button
              type="button"
              className={`product-pill ${!selectedProductName ? 'active' : ''}`}
              onClick={() => { setSelectedProductName(''); setPage(1); }}
            >
              📦 Tất cả ({allReviews.length})
            </button>
            {productsList.map((p) => (
              <button
                key={p.name}
                type="button"
                className={`product-pill ${selectedProductName === p.name ? 'active' : ''}`}
                onClick={() => { setSelectedProductName(p.name); setPage(1); }}
                title={`${p.pos} Tích cực, ${p.neu} Trung tính, ${p.neg} Tiêu cực`}
              >
                <span>{p.name}</span>
                <span className="product-pill-badge">{p.count}</span>
              </button>
            ))}
          </div>
        )}

        {/* Product Summary Header Card */}
        {selectedProductMeta && (
          <div className="product-summary-card">
            <div className="product-summary-header">
              <div className="product-summary-info">
                <div className="product-summary-icon">📦</div>
                <div>
                  <div className="product-summary-title">{selectedProductMeta.name}</div>
                  <div className="product-summary-meta">
                    {selectedProductMeta.count} đánh giá · {selectedProductMeta.pos} Tích cực · {selectedProductMeta.neu} Trung tính · {selectedProductMeta.neg} Tiêu cực
                  </div>
                </div>
              </div>
              <div className="product-summary-health">
                <div className="product-health-score">{selectedProductMeta.healthScore}%</div>
                <div className="product-health-label">Chỉ số hài lòng</div>
              </div>
            </div>
            <div className="product-sentiment-bar-track">
              <div className="product-bar-seg pos" style={{ width: `${(selectedProductMeta.pos / selectedProductMeta.count) * 100}%` }} title={`${selectedProductMeta.pos} Tích cực`} />
              <div className="product-bar-seg neu" style={{ width: `${(selectedProductMeta.neu / selectedProductMeta.count) * 100}%` }} title={`${selectedProductMeta.neu} Trung tính`} />
              <div className="product-bar-seg neg" style={{ width: `${(selectedProductMeta.neg / selectedProductMeta.count) * 100}%` }} title={`${selectedProductMeta.neg} Tiêu cực`} />
            </div>
          </div>
        )}

        {/* Review Cards (Level 3) */}
        <div className="review-feed__cards">
          {loading ? (
            Array.from({ length: 5 }).map((_, i) => (
              <div className="review-card review-card--skeleton" key={i}>
                <div className="skeleton" style={{ height: 14, width: '40%' }} />
                <div className="skeleton" style={{ height: 12, width: '100%' }} />
                <div className="skeleton" style={{ height: 12, width: '80%' }} />
                <div className="skeleton" style={{ height: 10, width: '50%' }} />
              </div>
            ))
          ) : displayedReviews.length === 0 ? (
            <div className="empty-state" style={{ padding: '36px 20px', textAlign: 'center', background: '#fff', borderRadius: 'var(--radius-xl)', border: '1px solid var(--color-slate-200)' }}>
              <Sparkles size={40} className="text-accent" style={{ margin: '0 auto 12px auto' }} />
              <h3 style={{ fontSize: '1.05rem', fontWeight: 700, color: 'var(--color-slate-900)', margin: '0 0 6px 0' }}>
                Chưa có dữ liệu đánh giá trong hệ thống
              </h3>
              <p style={{ fontSize: '0.85rem', color: 'var(--color-slate-500)', maxWidth: '420px', margin: '0 auto 20px auto', lineHeight: 1.5 }}>
                Bấm nút bên dưới để khởi tạo tự động đánh giá mẫu kèm phân tích AI ViSoBERT chi tiết (Insight khách hàng, Nguyên nhân & Đề xuất)!
              </p>
              <button 
                className="btn btn-primary"
                onClick={handleSeedMockData}
                disabled={seeding}
                style={{ margin: '0 auto', padding: '10px 20px' }}
              >
                {seeding ? (
                  <>
                    <RefreshCw size={16} className="spin" /> Đang khởi tạo dữ liệu AI...
                  </>
                ) : (
                  <>
                    <Zap size={16} /> Khởi Tạo Đánh Giá Mẫu & AI Insights
                  </>
                )}
              </button>
            </div>
          ) : (
            displayedReviews.map((r, idx) => {
              const si = sentimentInfo(r.overallSentiment);
              const sti = statusInfo(r.status);
              return (
                <div
                  key={r.id}
                  className={`review-card ${selectedReview?.id === r.id ? 'active' : ''}`}
                  onClick={() => handleOpenDetail(r)}
                  style={{ animationDelay: `${idx * 40}ms` }}
                >
                  <div className="review-card__top">
                    <div>
                      <span className="review-card__customer">{getCustomerName(r)}</span>
                      <PlatformBadge code={getPlatformCode(r)} />
                      <span className="review-card__store">· {getStoreName(r)}</span>
                    </div>
                    <div className="review-card__badges">
                      <span className={`badge ${si.cls}`}>{si.label}</span>
                      <span className={`badge ${sti.cls}`}>{sti.label}</span>
                    </div>
                  </div>

                  <StarRating rating={r.rating} />
                  <p className="review-card__text">{r.commentText}</p>

                  {/* Aspect Chips - ABSA analysis visible on card */}
                  {r.aspects?.length > 0 && (
                    <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4, marginTop: 4, marginBottom: 4 }}>
                      {r.aspects.slice(0, 4).map((a, idx) => {
                        const cls = a.sentiment === 'POS' ? 'aspect-chip--pos' : a.sentiment === 'NEG' ? 'aspect-chip--neg' : 'aspect-chip--neu';
                        return (
                          <span key={idx} className={`aspect-chip ${cls}`} style={{ fontSize: 10, padding: '2px 6px' }}>
                            {a.microAspect}: <strong>{a.sentiment}</strong>
                          </span>
                        );
                      })}
                      {r.aspects.length > 4 && (
                        <span style={{ fontSize: 10, color: 'var(--surface-400)', alignSelf: 'center' }}>+{r.aspects.length - 4}</span>
                      )}
                    </div>
                  )}

                  <div className="review-card__footer">
                    <span className="review-card__product">Sản phẩm: {r.productName || 'N/A'}</span>
                    <time>{r.reviewCreatedAt ? new Date(r.reviewCreatedAt).toLocaleString('vi-VN') : ''}</time>
                  </div>
                </div>
              );
            })
          )}
        </div>

        {/* Pagination */}
        {totalPages > 1 && (
          <div className="review-feed__pagination">
            <span className="review-feed__page-info">Trang {page}/{totalPages} · {totalCount} đánh giá</span>
            <div className="pagination">
              <button disabled={page <= 1} onClick={() => setPage(page - 1)}><ChevronLeft size={14} /></button>
              {Array.from({ length: Math.min(totalPages, 5) }, (_, i) => {
                let p;
                if (totalPages <= 5) p = i + 1;
                else if (page <= 3) p = i + 1;
                else if (page >= totalPages - 2) p = totalPages - 4 + i;
                else p = page - 2 + i;
                return (
                  <button key={p} className={p === page ? 'active' : ''} onClick={() => setPage(p)}>{p}</button>
                );
              })}
              <button disabled={page >= totalPages} onClick={() => setPage(page + 1)}><ChevronRight size={14} /></button>
            </div>
          </div>
        )}
      </div>

      {/* ── Right Panel: AI Detail Drawer ── */}
      <div className="review-detail">
        {!selectedReview && !detailLoading ? (
          <div className="review-detail--empty">
            <Eye size={40} strokeWidth={1.2} />
            <p>Chọn một đánh giá từ danh sách bên trái để xem phân tích AI chi tiết</p>
          </div>
        ) : detailLoading ? (
          <div className="review-detail__body">
            <div className="skeleton" style={{ height: 20, width: '60%' }} />
            <div className="skeleton" style={{ height: 80 }} />
            <div className="skeleton" style={{ height: 80 }} />
            <div className="skeleton" style={{ height: 40 }} />
          </div>
        ) : (
          <>
            <div className="review-detail__header">
              <h3><Brain size={16} /> AI ABSA Analysis</h3>
              <button className="review-detail__close" onClick={() => setSelectedReview(null)}><X size={16} /></button>
            </div>

            <div className="review-detail__body">
              {/* Original Review */}
              <div style={{ padding: '12px 14px', background: 'var(--surface-100)', borderRadius: 'var(--radius-md)', fontSize: 13, color: 'var(--surface-700)', lineHeight: 1.6 }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: 6, marginBottom: 6, fontSize: 11, fontWeight: 600, color: 'var(--surface-500)', textTransform: 'uppercase', letterSpacing: '.04em' }}>
                  <MessageSquare size={12} /> Bình luận gốc
                </div>
                "{selectedReview.commentText}"
                <div style={{ marginTop: 8, display: 'flex', gap: 8, fontSize: 12, color: 'var(--surface-400)' }}>
                  <span>{'⭐'.repeat(selectedReview.rating || 0)}</span>
                  <span>· {getCustomerName(selectedReview)}</span>
                </div>
              </div>

              {/* Overall Sentiment */}
              <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                <span style={{ fontSize: 12, fontWeight: 600, color: 'var(--surface-600)' }}>Cảm xúc tổng quan:</span>
                <span className={`badge ${sentimentInfo(selectedReview.aiAnalysis?.overallSentiment || selectedReview.overallSentiment).cls}`}>
                  {sentimentInfo(selectedReview.aiAnalysis?.overallSentiment || selectedReview.overallSentiment).label}
                </span>
              </div>

              {/* Customer Insight */}
              {selectedReview.aiAnalysis?.customerInsight && (
                <div className="insight-card insight-card--customer" style={{ animationDelay: '.1s' }}>
                  <div className="insight-card__label"><Sparkles size={13} /> Customer Insight</div>
                  <p className="insight-card__text">{selectedReview.aiAnalysis.customerInsight}</p>
                </div>
              )}

              {/* Root Cause */}
              {selectedReview.aiAnalysis?.rootCause && (
                <div className="insight-card insight-card--root" style={{ animationDelay: '.15s' }}>
                  <div className="insight-card__label"><AlertTriangle size={13} /> Nguyên nhân cốt lõi</div>
                  <p className="insight-card__text">{selectedReview.aiAnalysis.rootCause}</p>
                </div>
              )}

              {/* Business Recommendation */}
              {selectedReview.aiAnalysis?.businessRecommendation && (
                <div className="insight-card insight-card--recommendation" style={{ animationDelay: '.2s' }}>
                  <div className="insight-card__label"><Lightbulb size={13} /> Khuyến nghị cải thiện</div>
                  <p className="insight-card__text">{selectedReview.aiAnalysis.businessRecommendation}</p>
                </div>
              )}

              {/* Aspects */}
              {selectedReview.aspects?.length > 0 && (
                <div style={{ animationDelay: '.25s' }} className="animate-fade-in-up">
                  <div className="aspects-section__title">Khía cạnh phân tích ({selectedReview.aspects.length})</div>
                  <div className="aspects-grid">
                    {selectedReview.aspects.map((a, idx) => {
                      const cls = a.sentiment === 'POS' ? 'aspect-chip--pos' : a.sentiment === 'NEG' ? 'aspect-chip--neg' : 'aspect-chip--neu';
                      return (
                        <span key={a.id || idx} className={`aspect-chip ${cls}`} style={{ animationDelay: `${idx * 50}ms` }}>
                          {a.microAspect}: <strong>{a.sentiment}</strong>
                          {a.sentimentScore != null && <span className="aspect-chip__score">({(a.sentimentScore * 100).toFixed(0)}%)</span>}
                        </span>
                      );
                    })}
                  </div>
                </div>
              )}

              {/* Response History & Drafts */}
              {responseHistory.length > 0 && (
                <div className="response-section" style={{ marginBottom: 14 }}>
                  <h4 className="response-section__title">Lịch sử phản hồi & Bản nháp ({responseHistory.length})</h4>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                    {responseHistory.map((h) => (
                      <div
                        key={h.id}
                        style={{
                          padding: '10px 12px',
                          borderRadius: 'var(--radius-sm)',
                          background: h.status === 'DRAFT' ? '#fef3c7' : 'var(--surface-50)',
                          border: `1px solid ${h.status === 'DRAFT' ? '#fcd34d' : 'var(--surface-200)'}`,
                          fontSize: 12.5,
                        }}
                      >
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6, gap: 8 }}>
                          <span className={`badge ${h.status === 'SENT' ? 'badge--pos' : h.status === 'DRAFT' ? 'badge--neu' : h.status === 'FAILED' ? 'badge--neg' : 'badge--muted'}`}>
                            {h.status} · {h.responseType}
                          </span>
                          <span style={{ fontSize: 11, color: 'var(--surface-500)' }}>
                            {h.createdAt ? new Date(h.createdAt).toLocaleString('vi-VN') : ''}
                          </span>
                        </div>
                        <p style={{ margin: '0 0 8px', color: 'var(--surface-800)', lineHeight: 1.5 }}>{h.responseText}</p>
                        {h.status === 'DRAFT' && (
                          <button
                            type="button"
                            className="btn btn--primary btn--sm"
                            disabled={approvingId === h.id}
                            onClick={() => handleApproveDraft(h.id)}
                          >
                            {approvingId === h.id ? 'Đang duyệt...' : 'Duyệt & Gửi phản hồi'}
                          </button>
                        )}
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {/* Active Learning Feedback (REQ-SYS-02) */}
              <div style={{ marginTop: 8, marginBottom: 12, padding: 12, background: '#f8fafc', borderRadius: 8, border: '1px solid #e2e8f0' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
                  <span style={{ fontSize: 12.5, fontWeight: 600, color: '#334155' }}>Active Learning (Hiệu đính AI)</span>
                  <button
                    type="button"
                    className="btn btn--secondary btn--sm"
                    onClick={() => setShowFeedbackForm((v) => !v)}
                  >
                    {showFeedbackForm ? 'Thu gọn' : 'Hiệu đính nhãn AI'}
                  </button>
                </div>
                {feedbackMessage && (
                  <div style={{ marginTop: 8, fontSize: 12, color: '#15803d', display: 'flex', alignItems: 'center', gap: 6 }}>
                    <CheckCircle2 size={14} /> {feedbackMessage}
                  </div>
                )}
                {showFeedbackForm && (
                  <form onSubmit={handleSubmitLabelFeedback} style={{ marginTop: 10, display: 'flex', flexDirection: 'column', gap: 8 }}>
                    <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
                      <label style={{ fontSize: 12, color: '#475569' }}>Nhãn đúng:</label>
                      <select
                        className="input"
                        value={correctedOverall}
                        onChange={(e) => setCorrectedOverall(e.target.value)}
                        style={{ flex: 1 }}
                      >
                        <option value="POS">Tích cực (POS)</option>
                        <option value="NEU">Trung tính (NEU)</option>
                        <option value="NEG">Tiêu cực (NEG)</option>
                        <option value="MIXED">Hỗn hợp (MIXED)</option>
                      </select>
                    </div>
                    <input
                      type="text"
                      className="input"
                      placeholder="Ghi chú lý do hiệu đính (tùy chọn)..."
                      value={feedbackNotes}
                      onChange={(e) => setFeedbackNotes(e.target.value)}
                    />
                    <button type="submit" className="btn btn--primary btn--sm" disabled={submittingFeedback}>
                      {submittingFeedback ? 'Đang gửi...' : 'Gửi nhãn hiệu đính'}
                    </button>
                  </form>
                )}
              </div>

              {/* Response Form */}
              <div className="response-section">
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8, gap: 8 }}>
                  <h4 className="response-section__title" style={{ margin: 0 }}>
                    <Send size={14} style={{ display: 'inline', marginRight: 6 }} />
                    Gửi Phản hồi cho Khách hàng
                  </h4>
                  <button
                    type="button"
                    className="btn btn--secondary btn--sm"
                    onClick={handleGenerateAiReply}
                    disabled={generatingAiReply}
                  >
                    <Wand2 size={13} /> {generatingAiReply ? 'Đang tạo...' : 'Gợi ý trả lời AI (LLM)'}
                  </button>
                </div>
                <form onSubmit={handleSendResponse}>
                  <textarea
                    className="response-section__textarea"
                    rows={4}
                    value={responseText}
                    onChange={(e) => setResponseText(e.target.value)}
                    placeholder="Nhập nội dung phản hồi hoặc sử dụng gợi ý AI bên trên..."
                  />
                  <button type="submit" className="response-section__send" disabled={sendingResponse || !responseText.trim()}>
                    {sendingResponse ? 'Đang gửi...' : '✨ Gửi Phản hồi ngay'}
                  </button>
                </form>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
