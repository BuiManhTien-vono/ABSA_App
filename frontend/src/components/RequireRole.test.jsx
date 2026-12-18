import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import RequireRole from './RequireRole';
import { AuthContext, ROUTE_ROLES } from '../context/auth';

function renderAs(role, path = '/users', allowedRoles = ['ADMIN']) {
  return render(
    <AuthContext.Provider value={{ user: role ? { role } : null, ready: true }}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route element={<RequireRole allowedRoles={allowedRoles} />}>
            <Route path={path} element={<div>ALLOWED PAGE</div>} />
          </Route>
        </Routes>
      </MemoryRouter>
    </AuthContext.Provider>,
  );
}

describe('RequireRole', () => {
  it('lets ADMIN in', () => {
    renderAs('ADMIN');
    expect(screen.getByText('ALLOWED PAGE')).toBeTruthy();
  });
  it.each(['CSKH_STAFF', 'STORE_MANAGER'])('blocks %s with 403', (role) => {
    renderAs(role);
    expect(screen.queryByText('ALLOWED PAGE')).toBeNull();
    expect(screen.getByRole('alert')).toBeTruthy();
  });
  it.each(['/connect', '/templates'])('lets SUPER_ADMIN access %s', (path) => {
    renderAs('SUPER_ADMIN', path, ROUTE_ROLES[path]);
    expect(screen.getByText('ALLOWED PAGE')).toBeTruthy();
  });
  it.each(['/connect', '/templates'])('blocks CSKH_STAFF from %s with 403', (path) => {
    renderAs('CSKH_STAFF', path, ROUTE_ROLES[path]);
    expect(screen.queryByText('ALLOWED PAGE')).toBeNull();
    expect(screen.getByRole('alert')).toBeTruthy();
  });
});
