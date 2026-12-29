import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { AppRoutes } from '../../AppRoutes';
import { AuthContext } from '../../context/useAuth';
import type { AuthContextValue } from '../../context/useAuth';
import type { UserProfile, UserRole } from '../../types/auth';

function renderAppAtRoute(initialRoute: string, role: UserRole | null) {
  const user: UserProfile | null = role
    ? {
        id: '00000000-0000-0000-0000-000000000002',
        fullName: 'Carlos Mendoza',
        email: 'carlos.mendoza@resolvedesk.local',
        role,
        isActive: true,
        createdAtUtc: '2025-03-14T10:00:00Z',
      }
    : null;

  const authValue: AuthContextValue = {
    user,
    isAuthenticated: user !== null,
    isInitializing: false,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn().mockResolvedValue(undefined),
    refreshProfile: vi.fn(),
  };

  render(
    <MemoryRouter initialEntries={[initialRoute]}>
      <AuthContext.Provider value={authValue}>
        <AppRoutes />
      </AuthContext.Provider>
    </MemoryRouter>,
  );
}

describe('ProtectedRoute y RoleGuard', () => {
  it('redirige usuarios no autenticados desde rutas protegidas hacia /login', () => {
    renderAppAtRoute('/tickets', null);

    expect(
      screen.getByRole('heading', { name: 'Iniciar sesión' }),
    ).toBeInTheDocument();
  });

  it('muestra Acceso denegado (403) cuando Solicitante intenta ingresar a /dashboard', () => {
    renderAppAtRoute('/dashboard', 'Solicitante');

    expect(screen.getByText('Error 403')).toBeInTheDocument();
    expect(
      screen.getByRole('heading', { name: 'Acceso denegado' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'Volver a Bandeja de Tickets' }),
    ).toHaveAttribute('href', '/tickets');
  });

  it('muestra Acceso denegado (403) cuando Agente intenta ingresar a /admin/categories', () => {
    renderAppAtRoute('/admin/categories', 'Agente');

    expect(screen.getByText('Error 403')).toBeInTheDocument();
    expect(
      screen.getByRole('heading', { name: 'Acceso denegado' }),
    ).toBeInTheDocument();
  });

  it('permite acceso a /admin/categories cuando el usuario tiene rol Administrador', () => {
    renderAppAtRoute('/admin/categories', 'Administrador');

    expect(
      screen.getByRole('heading', { name: 'Gestión de Categorías' }),
    ).toBeInTheDocument();
  });
});
