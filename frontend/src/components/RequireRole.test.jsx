import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import RequireRole from './RequireRole';
import { AuthContext } from '../context/auth';

function renderAs(role) {
  return render(
    <AuthContext.Provider value={{ user: role ? { role } : null, ready: true }}>
      <MemoryRouter initialEntries={['/users']}>
        <Routes>
          <Route element={<RequireRole allowedRoles={['ADMIN']} />}>
            <Route path="/users" element={<div>USERS PAGE</div>} />
          </Route>
        </Routes>
      </MemoryRouter>
    </AuthContext.Provider>,
  );
}

describe('RequireRole', () => {
  it('lets ADMIN in', () => {
    renderAs('ADMIN');
    expect(screen.getByText('USERS PAGE')).toBeTruthy();
  });
  it.each(['CSKH_STAFF', 'STORE_MANAGER'])('blocks %s with 403', (role) => {
    renderAs(role);
    expect(screen.queryByText('USERS PAGE')).toBeNull();
    expect(screen.getByRole('alert')).toBeTruthy();
  });
});
