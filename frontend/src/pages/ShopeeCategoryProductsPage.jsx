import { Navigate, useParams } from 'react-router-dom';

export default function ShopeeCategoryProductsPage() {
  const { shopId } = useParams();
  return <Navigate to={shopId ? `/products/store/${shopId}` : '/products/shopee'} replace />;
}
