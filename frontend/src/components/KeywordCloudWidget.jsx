import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Cloud, AlertTriangle, Sparkles } from 'lucide-react';
import reportService from '../services/reportService';
import './KeywordCloudWidget.css';

export default function KeywordCloudWidget({ storeId = '', platformCode = '', dateFrom = '' }) {
  const navigate = useNavigate();
  const [sentiment, setSentiment] = useState('NEG');
  const [keywords, setKeywords] = useState([]);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    let active = true;
    setLoading(true);
    reportService
      .getKeywords({
        storeId: storeId || undefined,
        platformCode: platformCode || undefined,
        from: dateFrom || undefined,
        sentiment,
        top: 30,
      })
      .then((res) => {
        if (active && Array.isArray(res)) {
          setKeywords(res);
        }
      })
      .catch(() => {
        if (active) setKeywords([]);
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, [storeId, platformCode, dateFrom, sentiment]);

  const maxCount = keywords.reduce((m, k) => Math.max(m, k.occurrence_count ?? k.occurrenceCount ?? 1), 1);

  const handleKeywordClick = (kw) => {
    const word = kw.keyword;
    const domSent = kw.dominant_sentiment ?? kw.dominantSentiment ?? (sentiment === 'ALL' ? '' : sentiment);
    const params = new URLSearchParams();
    params.set('keyword', word);
    if (domSent && domSent !== 'ALL') {
      params.set('sentiment', domSent);
      if (domSent === 'NEG') {
        params.set('includeMixed', 'true');
      }
    }
    if (storeId) {
      params.set('storeId', storeId);
    }
    navigate(`/reviews?${params.toString()}`);
  };

  return (
    <section className="keyword-cloud-card" aria-label="Đám mây từ khóa nổi bật">
      <div className="keyword-cloud-header">
        <div className="keyword-cloud-title">
          <Cloud size={17} />
          <div>
            <h2>Top Từ Khóa & Vấn Đề Nổi Cộm (Word Cloud)</h2>
            <p>Bấm vào từ khóa để lọc nhanh các bình luận liên quan trên Review Feed</p>
          </div>
        </div>

        <div className="keyword-cloud-filters" role="group" aria-label="Lọc cảm xúc từ khóa">
          {[
            { key: 'NEG', label: 'Phàn nàn (NEG)' },
            { key: 'POS', label: 'Khen ngợi (POS)' },
            { key: 'ALL', label: 'Tất cả' },
          ].map((opt) => (
            <button
              key={opt.key}
              type="button"
              className={`keyword-filter-btn ${sentiment === opt.key ? 'active' : ''}`}
              onClick={() => setSentiment(opt.key)}
            >
              {opt.label}
            </button>
          ))}
        </div>
      </div>

      {loading ? (
        <div className="keyword-cloud-empty">Đang tổng hợp từ khóa nổi bật...</div>
      ) : keywords.length === 0 ? (
        <div className="keyword-cloud-empty">
          Chưa có từ khóa trích xuất nào cho bộ lọc hiện tại.
        </div>
      ) : (
        <div className="keyword-cloud-tags">
          {keywords.map((item) => {
            const count = item.occurrence_count ?? item.occurrenceCount ?? 1;
            const dom = (item.dominant_sentiment ?? item.dominantSentiment ?? 'NEG').toUpperCase();
            const ratio = count / maxCount;
            const fontSize = (0.78 + ratio * 0.55).toFixed(2);
            const toneClass =
              dom === 'NEG' || dom === 'MIXED'
                ? 'keyword-tag--neg'
                : dom === 'POS'
                ? 'keyword-tag--pos'
                : 'keyword-tag--neu';

            return (
              <button
                key={item.keyword}
                type="button"
                className={`keyword-tag ${toneClass}`}
                style={{ fontSize: `${fontSize}rem` }}
                onClick={() => handleKeywordClick(item)}
                title={`Xuất hiện ${count} lần · Trọng số TB ${(item.avg_weight ?? item.avgWeight ?? 1).toFixed(2)}`}
              >
                {dom === 'NEG' ? <AlertTriangle size={12} /> : <Sparkles size={12} />}
                <span>{item.keyword}</span>
                <small>{count}</small>
              </button>
            );
          })}
        </div>
      )}
    </section>
  );
}

