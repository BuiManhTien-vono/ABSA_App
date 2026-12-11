import { Navigate, useParams } from 'react-router-dom';

export default function ShopeeProductDetailPage() {
  const { shopId, productId } = useParams();
  return (
    <Navigate
      to={shopId && productId ? `/products/store/${shopId}/${productId}` : '/products/shopee'}
      replace
    />
  );
}
