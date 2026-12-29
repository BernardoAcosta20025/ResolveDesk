import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { AuthContext } from '../../context/useAuth';
import type { AuthContextValue } from '../../context/useAuth';
import type { UserProfile, UserRole } from '../../types/auth';
import { MainLayout } from './MainLayout';

function renderLayoutWithRole(role: UserRole) {
  const user: UserProfile = {
    id: '00000000-0000-0000-0000-000000000001',
    fullName: 'Laura Gómez',
    email: 'laura.gomez@resolvedesk.local',
    role,
    isActive: true,
    createdAtUtc: '2025-03-14T10:00:00Z',
  };

  const authValue: AuthContextValue = {
    user,
    isAuthenticated: true,
    isInitializing: false,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn().mockResolvedValue(undefined),
    refreshProfile: vi.fn(),
  };

  render(
    <MemoryRouter initialEntries={['/tickets']}>
      <AuthContext.Provider value={authValue}>
        <Routes>
          <Route element={<MainLayout />}>
            <Route path="/tickets" element={<div>Contenido Bandeja</div>} />
            <Route path="/profile" element={<div>Contenido Perfil</div>} />
          </Route>
          <Route path="/login" element={<div>Pantalla Login</div>} />
        </Routes>
      </AuthContext.Provider>
    </MemoryRouter>,
  );

  return { authValue };
}

describe('MainLayout — navegación dinámica RBAC, pie de sidebar y campana de notificaciones', () => {
  it('muestra únicamente los enlaces de Solicitante sin Dashboard KPIs ni sección ADMINISTRACIÓN', () => {
    renderLayoutWithRole('Solicitante');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Perfil' })).toBeInTheDocument();

    expect(within(nav).queryByRole('link', { name: 'Dashboard KPIs' })).not.toBeInTheDocument();
    expect(within(nav).queryByText(/administración/i)).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Categorías' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Políticas SLA' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Usuarios y Roles' })).not.toBeInTheDocument();
  });

  it('muestra Dashboard KPIs y Nuevo Ticket para Agente pero oculta completamente ADMINISTRACIÓN', () => {
    renderLayoutWithRole('Agente');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Dashboard KPIs' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Perfil' })).toBeInTheDocument();

    expect(within(nav).queryByText(/administración/i)).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Categorías' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Políticas SLA' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Usuarios y Roles' })).not.toBeInTheDocument();
  });

  it('muestra todas las secciones incluyendo ADMINISTRACIÓN para Administrador', () => {
    renderLayoutWithRole('Administrador');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Dashboard KPIs' })).toBeInTheDocument();
    expect(within(nav).getByText(/administración/i)).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Categorías' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Políticas SLA' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Usuarios y Roles' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Perfil' })).toBeInTheDocument();
  });

  it('muestra Mesa operativa · v1.0 (sin v2.4) y campana en 0 sin badge fijo "4"', async () => {
    const user = userEvent.setup();
    renderLayoutWithRole('Administrador');

    expect(screen.getByText('Mesa operativa · v1.0')).toBeInTheDocument();
    expect(screen.queryByText(/v2\.4/i)).not.toBeInTheDocument();

    const notifButton = screen.getByRole('button', { name: 'Notificaciones' });
    expect(within(notifButton).queryByText('4')).not.toBeInTheDocument();

    await user.click(notifButton);
    expect(screen.getByText('0 nuevas')).toBeInTheDocument();
    expect(screen.getByText(/\/hubs\/tickets/)).toBeInTheDocument();
  });
});
