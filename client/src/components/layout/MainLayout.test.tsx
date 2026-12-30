import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { AuthContext } from '../../context/useAuth';
import type { AuthContextValue } from '../../context/useAuth';
import {
  DEFAULT_SIGNALR_CONTEXT_VALUE,
  SignalRContext,
} from '../../context/useSignalR';
import type { SignalRContextValue } from '../../context/useSignalR';
import type { UserProfile, UserRole } from '../../types/auth';
import { MainLayout } from './MainLayout';

function renderLayoutWithRole(
  role: UserRole,
  signalROverrides: Partial<SignalRContextValue> = {},
) {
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

  const signalRValue: SignalRContextValue = {
    ...DEFAULT_SIGNALR_CONTEXT_VALUE,
    connectionState: 'connected',
    markAsRead: vi.fn(),
    markAllAsRead: vi.fn(),
    ...signalROverrides,
  };

  render(
    <MemoryRouter initialEntries={['/tickets']}>
      <AuthContext.Provider value={authValue}>
        <SignalRContext.Provider value={signalRValue}>
          <Routes>
            <Route element={<MainLayout />}>
              <Route path="/tickets" element={<div>Contenido Bandeja</div>} />
              <Route path="/tickets/:id" element={<div>Detalle Ticket Vivo</div>} />
              <Route path="/profile" element={<div>Contenido Perfil</div>} />
            </Route>
            <Route path="/login" element={<div>Pantalla Login</div>} />
          </Routes>
        </SignalRContext.Provider>
      </AuthContext.Provider>
    </MemoryRouter>,
  );

  return { authValue, signalRValue };
}

describe('MainLayout — navegación dinámica RBAC, pie de sidebar y campana de notificaciones', () => {
  it('muestra únicamente los enlaces de Solicitante en Operación sin Dashboard KPIs, ADMINISTRACIÓN ni Perfil redundante', () => {
    renderLayoutWithRole('Solicitante');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();

    expect(within(nav).queryByRole('link', { name: 'Dashboard KPIs' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Perfil' })).not.toBeInTheDocument();
    expect(within(nav).queryByText(/administración/i)).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Categorías' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Políticas SLA' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Usuarios y Roles' })).not.toBeInTheDocument();
  });

  it('muestra Dashboard KPIs y Nuevo Ticket para Agente pero oculta completamente ADMINISTRACIÓN y Perfil en sidebar', () => {
    renderLayoutWithRole('Agente');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Dashboard KPIs' })).toBeInTheDocument();

    expect(within(nav).queryByRole('link', { name: 'Perfil' })).not.toBeInTheDocument();
    expect(within(nav).queryByText(/administración/i)).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Categorías' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Políticas SLA' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Usuarios y Roles' })).not.toBeInTheDocument();
  });

  it('muestra Operación y ADMINISTRACIÓN para Administrador sin Perfil redundante en sidebar', () => {
    renderLayoutWithRole('Administrador');

    const nav = screen.getByRole('navigation', { name: 'Menú por rol' });
    expect(within(nav).getByRole('link', { name: 'Bandeja de Tickets' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Nuevo Ticket' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Dashboard KPIs' })).toBeInTheDocument();
    expect(within(nav).getByText(/administración/i)).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Categorías' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Políticas SLA' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Usuarios y Roles' })).toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Perfil' })).not.toBeInTheDocument();
  });

  it('mantiene el enlace Perfil disponible dentro del menú desplegable de usuario en Topbar', async () => {
    const user = userEvent.setup();
    renderLayoutWithRole('Solicitante');

    const userMenuButton = screen.getByRole('button', { name: /laura gómez/i });
    await user.click(userMenuButton);

    const menu = screen.getByRole('menu', { name: 'Menú de usuario' });
    const profileItem = within(menu).getByRole('menuitem', { name: 'Perfil' });
    expect(profileItem).toHaveAttribute('href', '/profile');
    expect(within(menu).getByRole('menuitem', { name: 'Cerrar sesión' })).toBeInTheDocument();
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

  it('muestra notificaciones reales de SignalR, permite marcarlas como leídas y navegar al ticket', async () => {
    const user = userEvent.setup();
    const { signalRValue } = renderLayoutWithRole('Agente', {
      connectionState: 'reconnecting',
      unreadCount: 1,
      notifications: [
        {
          id: 'notif-1',
          ticketId: 'ticket-42',
          folio: 'TCK-2026-0042',
          type: 'SlaAlertTriggered',
          message: 'SLA vencido en Caída de VPN',
          severity: 'error',
          occurredAtUtc: '2026-12-29T12:15:00Z',
          read: false,
        },
      ],
    });

    expect(screen.getByLabelText('Tiempo real: reconectando...')).toBeInTheDocument();

    const notifButton = screen.getByRole('button', {
      name: 'Notificaciones, 1 sin leer',
    });
    await user.click(notifButton);

    expect(screen.getByText('TCK-2026-0042')).toBeInTheDocument();

    const markAllButton = screen.getByRole('button', {
      name: 'Marcar todas como leídas',
    });
    await user.click(markAllButton);
    expect(signalRValue.markAllAsRead).toHaveBeenCalledTimes(1);

    const ticketLink = screen.getByRole('link', { name: /TCK-2026-0042/i });
    await user.click(ticketLink);

    expect(signalRValue.markAsRead).toHaveBeenCalledWith('notif-1');
    expect(
      screen.queryByRole('dialog', { name: 'Notificaciones' }),
    ).not.toBeInTheDocument();
    expect(screen.getByText('Detalle Ticket Vivo')).toBeInTheDocument();
  });
});
