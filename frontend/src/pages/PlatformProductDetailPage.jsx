import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, MessageSquare, Star } from 'lucide-react';
import productService from '../services/productService';
import './PlatformProductDetailPage.css';
import ProductThumbnail from '../components/common/ProductThumbnail';

export default function PlatformProductDetailPage() {
  const { platformCode, id } = useParams();
  const [product, setProduct] = useState(null);
  const [summary, setSummary] = useState(null);
  const [reviews, setReviews] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;
    async function loadDetail() {
      try {
        setLoading(true);
        setError('');
        const [pRes, sRes, rRes] = await Promise.all([
          productService.getProductById(id),
          productService.getSentimentSummary(id).catch(() => null),
          productService.getProductReviews(id, { page: 1, pageSize: 50 }).catch(() => ({ items: [] })),
        ]);
        if (!active) return;
        setProduct({
          id: pRes.id,
          name: pRes.name ?? '',
          sku: pRes.sku ?? '',
          storeName: pRes.storeName ?? pRes.store_name ?? '',
          categoryName: pRes.categoryName ?? pRes.category_name ?? 'Tổng hợp',
          imageUrl: pRes.imageUrl ?? pRes.image_url ?? '',
          reviewCount: pRes.reviewCount ?? pRes.review_count ?? 0,
          averageRating: Number(pRes.averageRating ?? pRes.average_rating ?? 0),
        });
        if (sRes) {
          setSummary({
            posCount: sRes.posCount ?? sRes.pos_count ?? 0,
            neuCount: sRes.neuCount ?? sRes.neu_count ?? 0,
            negCount: sRes.negCount ?? sRes.neg_count ?? 0,
          });
        }
        setReviews((rRes?.items || []).map((r) => ({
          id: r.id,
          rating: r.rating ?? 5,
          commentText: r.commentText ?? r.comment_text ?? '',
          customerName: r.customerName ?? r.customer_name ?? 'Khách hàng',
          overallSentiment: r.overallSentiment ?? r.overall_sentiment ?? 'NEU',
          reviewCreatedAt: r.reviewCreatedAt ?? r.review_created_at ?? null,
        })));
      } catch (err) {
        if (active) setError(err?.message || 'Không tìm thấy sản phẩm.');
      } finally {
        if (active) setLoading(false);
      }
    }
    loadDetail();
    return () => { active = false; };
  }, [id]);

  if (loading) {
    return <div style={{ padding: 48, textAlign: 'center', color: '#64748b' }}>Đang tải chi tiết sản phẩm...</div>;
  }

  if (error || !product) {
    return (
      <div style={{ padding: 24, maxWidth: 960, margin: '0 auto' }}>
        <Link to={`/products/${platformCode}`} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, color: '#4f46e5', textDecoration: 'none', fontSize: 13, fontWeight: 600 }}>
          <ArrowLeft size={15} /> Quay lại danh sách
        </Link>
        <div style={{ marginTop: 20, padding: 20, borderRadius: 10, background: '#fef2f2', color: '#b91c1c', border: '1px solid #fecaca' }}>
          {error || 'Không tìm thấy sản phẩm.'}
        </div>
      </div>
    );
  }

  return (
    <div style={{ padding: 24, maxWidth: 1100, margin: '0 auto' }}>
      <Link to={`/products/${platformCode}`} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, color: '#4f46e5', textDecoration: 'none', fontSize: 13, fontWeight: 600, marginBottom: 16 }}>
        <ArrowLeft size={15} /> Quay lại sản phẩm {platformCode?.toUpperCase()}
      </Link>

      <div style={{ background: '#fff', borderRadius: 12, border: '1px solid #e2e8f0', padding: 22, marginBottom: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 12 }}>
          <div>
            <ProductThumbnail src={product.imageUrl} alt={product.name} width={112} height={112} borderRadius={12} style={{ marginBottom: 12 }} />
            <span style={{ fontSize: 11.5, fontWeight: 600, padding: '3px 10px', borderRadius: 999, background: '#eef2ff', color: '#4338ca' }}>
              {product.categoryName} · SKU: {product.sku}
            </span>
            <h1 style={{ fontSize: 20, fontWeight: 700, color: '#0f172a', margin: '10px 0 6px' }}>{product.name}</h1>
            <p style={{ margin: 0, fontSize: 13, color: '#64748b' }}>Gian hàng: <strong>{product.storeName}</strong></p>
          </div>
          <div style={{ textAlign: 'right' }}>
            <div style={{ fontSize: 24, fontWeight: 700, color: '#d97706', display: 'inline-flex', alignItems: 'center', gap: 6 }}>
              <Star size={20} fill="#d97706" /> {product.averageRating.toFixed(1)}
            </div>
            <div style={{ fontSize: 12.5, color: '#64748b' }}>{product.reviewCount} đánh giá</div>
          </div>
        </div>

        {summary && (
          <div style={{ display: 'flex', gap: 12, marginTop: 16, paddingTop: 14, borderTop: '1px solid #f1f5f9', fontSize: 12.5 }}>
            <span style={{ padding: '4px 10px', borderRadius: 8, background: '#dcfce7', color: '#166534', fontWeight: 600 }}>Tích cực: {summary.posCount}</span>
            <span style={{ padding: '4px 10px', borderRadius: 8, background: '#fef9c3', color: '#854d0e', fontWeight: 600 }}>Trung tính: {summary.neuCount}</span>
            <span style={{ padding: '4px 10px', borderRadius: 8, background: '#fee2e2', color: '#b91c1c', fontWeight: 600 }}>Tiêu cực: {summary.negCount}</span>
          </div>
        )}
      </div>

      <h2 style={{ fontSize: 15.5, fontWeight: 600, color: '#1e293b', marginBottom: 12 }}>
        <MessageSquare size={16} style={{ verticalAlign: 'text-bottom', marginRight: 6 }} />
        Đánh giá khách hàng ({reviews.length})
      </h2>

      {reviews.length === 0 ? (
        <div style={{ background: '#fff', padding: 32, borderRadius: 12, border: '1px solid #e2e8f0', textAlign: 'center', color: '#64748b', fontSize: 13 }}>
          Chưa có đánh giá nào cho sản phẩm này.
        </div>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          {reviews.map((r) => (
            <div key={r.id} style={{ background: '#fff', padding: 16, borderRadius: 10, border: '1px solid #e2e8f0' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 6, fontSize: 12.5 }}>
                <strong>{r.customerName} · {'⭐'.repeat(r.rating)}</strong>
                <span style={{ fontWeight: 600, color: r.overallSentiment === 'POS' ? '#16a34a' : r.overallSentiment === 'NEG' ? '#dc2626' : '#64748b' }}>
                  {r.overallSentiment}
                </span>
              </div>
              <p style={{ margin: 0, fontSize: 13.5, color: '#334155', lineHeight: 1.55 }}>{r.commentText}</p>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
