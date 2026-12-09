import { Outlet } from 'react-router-dom';
import { useAuth } from '../context/auth';
import ForbiddenPage from '../pages/ForbiddenPage';

export default function RequireRole({ allowedRoles = [] }) {
  const { user } = useAuth();
  if (!user || !allowedRoles.includes(user.role)) {
    return <ForbiddenPage />;
  }
  return <Outlet />;
}
