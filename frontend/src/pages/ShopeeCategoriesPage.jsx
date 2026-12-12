import { Navigate, useParams } from 'react-router-dom';

export default function ShopeeCategoriesPage() {
  const { shopId } = useParams();
  return <Navigate to={shopId ? `/products/store/${shopId}` : '/products/shopee'} replace />;
}
