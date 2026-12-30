import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { categoriesApi } from '../../api/categoriesApi';
import { ticketsApi } from '../../api/ticketsApi';
import { AuthContext } from '../../context/useAuth';
import type { AuthContextValue } from '../../context/useAuth';
import {
  DEFAULT_SIGNALR_CONTEXT_VALUE,
  SignalRContext,
} from '../../context/useSignalR';
import type {
  SignalRContextValue,
  SignalREventListener,
} from '../../context/useSignalR';
import type { UserProfile, UserRole } from '../../types/auth';
import type { SignalREventMap, SignalREventName } from '../../types/realtime';
import type {
  AssignableAgentDto,
  CategoryDto,
  PagedResult,
  TicketSummaryDto,
} from '../../types/tickets';
import { TicketsInboxPage } from './TicketsInboxPage';

const SAMPLE_CATEGORIES: CategoryDto[] = [
  { id: 1, name: 'Soporte Técnico', description: 'TI', isActive: true },
  { id: 2, name: 'Accesos y Cuentas', description: 'IAM', isActive: true },
];

const SAMPLE_AGENTS: AssignableAgentDto[] = [
  {
    id: 'agent-1',
    fullName: 'Laura Gómez',
    email: 'laura.gomez@resolvedesk.local',
    role: 'Agente',
  },
  {
    id: 'agent-2',
    fullName: 'Miguel Torres',
    email: 'miguel.torres@resolvedesk.local',
    role: 'Administrador',
  },
];

function createTicketSummary(
  overrides: Partial<TicketSummaryDto> = {},
): TicketSummaryDto {
  return {
    id: 'ticket-1',
    folio: 'TCK-2026-0001',
    title: 'Falla en acceso VPN corporativo',
    status: 'Nuevo',
    priority: 'Alta',
    categoryId: 1,
    categoryName: 'Soporte Técnico',
    requesterId: 'sol-1',
    requesterName: 'Sofía Ramírez',
    assignedAgentId: null,
    assignedAgentName: null,
    createdAtUtc: '2026-12-29T10:00:00Z',
    slaDueAtUtc: '2026-12-29T18:00:00Z',
    slaPausedAtUtc: null,
    slaAccumulatedPausedSeconds: 0,
    slaWarningSentAtUtc: null,
    slaBreachedAtUtc: null,
    isSlaBreached: false,
    slaStatus: 'OnTrack',
    rowVersion: 7,
    ...overrides,
  };
}

function createPagedResult(
  items: TicketSummaryDto[],
  overrides: Partial<PagedResult<TicketSummaryDto>> = {},
): PagedResult<TicketSummaryDto> {
  return {
    items,
    page: 1,
    pageSize: 20,
    totalCount: items.length,
    totalPages: items.length === 0 ? 0 : 1,
    ...overrides,
  };
}

function createConflictError(): AxiosError {
  const config: InternalAxiosRequestConfig = {
    headers: new AxiosHeaders(),
  };
  const response: AxiosResponse = {
    status: 409,
    statusText: 'Conflict',
    headers: {},
    config,
    data: {
      status: 409,
      title: 'Conflicto de recurso',
      detail:
        'El ticket fue modificado por otro usuario. Recarga el registro e intenta nuevamente.',
    },
  };
  return new AxiosError('Conflict', 'ERR_BAD_REQUEST', config, null, response);
}

function LocationSearchProbe() {
  const location = useLocation();
  return <span data-testid="location-search">{location.search}</span>;
}

function createMockSignalRBus() {
  const listeners = new Map<SignalREventName, Set<(payload: unknown) => void>>();

  const value: SignalRContextValue = {
    ...DEFAULT_SIGNALR_CONTEXT_VALUE,
    connectionState: 'connected',
    subscribe<K extends SignalREventName>(
      eventName: K,
      listener: SignalREventListener<K>,
    ) {
      let set = listeners.get(eventName);
      if (!set) {
        set = new Set();
        listeners.set(eventName, set);
      }
      const wrapped = listener as (payload: unknown) => void;
      set.add(wrapped);
      return () => {
        listeners.get(eventName)?.delete(wrapped);
      };
    },
  };

  function emit<K extends SignalREventName>(
    eventName: K,
    payload: SignalREventMap[K],
  ) {
    const handlers = listeners.get(eventName);
    if (!handlers) {
      return;
    }
    for (const handler of handlers) {
      handler(payload);
    }
  }

  return { value, emit };
}

function renderInbox({
  role,
  userId = 'agent-1',
  initialUrl = '/tickets',
  signalRValue,
}: {
  role: UserRole;
  userId?: string;
  initialUrl?: string;
  signalRValue?: SignalRContextValue;
}) {
  const user: UserProfile = {
    id: userId,
    fullName: role === 'Solicitante' ? 'Sofía Ramírez' : 'Laura Gómez',
    email:
      role === 'Solicitante'
        ? 'sofia@resolvedesk.local'
        : 'laura.gomez@resolvedesk.local',
    role,
    isActive: true,
    createdAtUtc: '2026-12-01T10:00:00Z',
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

  return render(
    <MemoryRouter initialEntries={[initialUrl]}>
      <AuthContext.Provider value={authValue}>
        <SignalRContext.Provider
          value={signalRValue ?? DEFAULT_SIGNALR_CONTEXT_VALUE}
        >
          <Routes>
            <Route
              path="/tickets"
              element={
                <>
                  <TicketsInboxPage />
                  <LocationSearchProbe />
                </>
              }
            />
            <Route path="/tickets/new" element={<div>Vista Crear Ticket</div>} />
            <Route path="/tickets/:id" element={<div>Vista Detalle Ticket</div>} />
          </Routes>
        </SignalRContext.Provider>
      </AuthContext.Provider>
    </MemoryRouter>,
  );
}

describe('V4 TicketsInboxPage — Bandeja responsiva por rol, filtros URL y SignalR', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(categoriesApi, 'getCategories').mockResolvedValue(SAMPLE_CATEGORIES);
    vi.spyOn(ticketsApi, 'getAssignableAgents').mockResolvedValue(SAMPLE_AGENTS);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('para Solicitante renderiza Mis Tickets sin pestañas de staff ni selector de agente', async () => {
    const getTicketsSpy = vi
      .spyOn(ticketsApi, 'getTickets')
      .mockResolvedValue(createPagedResult([createTicketSummary()]));

    renderInbox({ role: 'Solicitante', userId: 'sol-1' });

    expect(
      screen.getByRole('heading', { name: 'Mis Tickets' }),
    ).toBeInTheDocument();
    expect(screen.queryByRole('tablist')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Agente')).not.toBeInTheDocument();

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenCalledWith({
        page: 1,
        pageSize: 20,
      });
    });

    expect(ticketsApi.getAssignableAgents).not.toHaveBeenCalled();
    expect(screen.getAllByText('TCK-2026-0001').length).toBeGreaterThan(0);
    expect(screen.queryByRole('button', { name: /Asignarme/i })).not.toBeInTheDocument();
  });

  it('para Agente cambia entre Mis asignados, Cola general (unassignedOnly=true) y Todos con selector de agentes', async () => {
    const user = userEvent.setup();
    const getTicketsSpy = vi
      .spyOn(ticketsApi, 'getTickets')
      .mockResolvedValue(createPagedResult([createTicketSummary()]));

    renderInbox({ role: 'Agente', userId: 'agent-1' });

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenCalledWith({
        page: 1,
        pageSize: 20,
        assignedAgentId: 'agent-1',
      });
    });

    // Cambiar a Cola general (Sin asignar)
    await user.click(
      screen.getByRole('tab', { name: 'Cola general (Sin asignar)' }),
    );

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenLastCalledWith({
        page: 1,
        pageSize: 20,
        unassignedOnly: true,
      });
    });
    expect(screen.queryByLabelText('Agente')).not.toBeInTheDocument();

    // Cambiar a Todos los tickets y filtrar por otro agente
    await user.click(screen.getByRole('tab', { name: 'Todos los tickets' }));

    const agentSelect = await screen.findByLabelText('Agente');
    await user.selectOptions(agentSelect, 'agent-2');

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenLastCalledWith({
        page: 1,
        pageSize: 20,
        assignedAgentId: 'agent-2',
      });
    });
    expect(screen.getByTestId('location-search').textContent).toContain(
      'assignedAgentId=agent-2',
    );
  });

  it('persiste filtros en la URL, aplica debounce de 350 ms al buscar y reinicia con Limpiar filtros', async () => {
    const getTicketsSpy = vi
      .spyOn(ticketsApi, 'getTickets')
      .mockResolvedValue(createPagedResult([createTicketSummary()]));

    renderInbox({
      role: 'Administrador',
      userId: 'agent-2',
      initialUrl: '/tickets?tab=all&status=EnProgreso&priority=Critica&categoryId=1',
    });

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenCalledWith({
        page: 1,
        pageSize: 20,
        status: 'EnProgreso',
        priority: 'Critica',
        categoryId: 1,
      });
    });

    vi.useFakeTimers();

    const searchInput = screen.getByLabelText('Buscar por folio o título');
    fireEvent.change(searchInput, { target: { value: 'VPN' } });

    // Antes de 350 ms no debe disparar petición con search
    act(() => {
      vi.advanceTimersByTime(200);
    });
    expect(getTicketsSpy).toHaveBeenCalledTimes(1);

    // Tras completar 350 ms actualiza URL y dispara consulta
    await act(async () => {
      vi.advanceTimersByTime(200);
      await Promise.resolve();
    });

    expect(getTicketsSpy).toHaveBeenLastCalledWith({
      page: 1,
      pageSize: 20,
      status: 'EnProgreso',
      priority: 'Critica',
      categoryId: 1,
      search: 'VPN',
    });

    vi.useRealTimers();

    // Limpiar filtros reinicia query params de filtros y vuelve a página 1
    fireEvent.click(screen.getByRole('button', { name: 'Limpiar filtros' }));

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenLastCalledWith({
        page: 1,
        pageSize: 20,
      });
    });
    expect(screen.getByTestId('location-search').textContent).not.toContain('status=');
    expect(screen.getByTestId('location-search').textContent).not.toContain('search=');
  });

  it('ejecuta acción rápida Asignarme sin navegar y maneja 409 Conflict recargando la bandeja', async () => {
    const user = userEvent.setup();
    const ticket = createTicketSummary({
      id: 'ticket-unassigned',
      folio: 'TCK-2026-0099',
      assignedAgentId: null,
      rowVersion: 11,
    });

    const getTicketsSpy = vi
      .spyOn(ticketsApi, 'getTickets')
      .mockResolvedValue(createPagedResult([ticket]));

    const assignSpy = vi
      .spyOn(ticketsApi, 'assignTicket')
      .mockRejectedValueOnce(createConflictError());

    renderInbox({
      role: 'Agente',
      userId: 'agent-1',
      initialUrl: '/tickets?tab=unassigned',
    });

    const table = await screen.findByRole('table');
    const assignBtn = within(table).getByRole('button', { name: 'Asignarme' });
    await user.click(assignBtn);

    expect(assignSpy).toHaveBeenCalledWith('ticket-unassigned', {
      agentId: 'agent-1',
      rowVersion: 11,
    });

    // No navegó al detalle (stopPropagation) y mostró banner de conflicto 409 + recargó
    expect(screen.queryByText('Vista Detalle Ticket')).not.toBeInTheDocument();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('TCK-2026-0099');
    expect(getTicketsSpy).toHaveBeenCalledTimes(2);
  });

  it('muestra estados vacíos diferenciados sin tickets vs sin coincidencias con filtros activos', async () => {
    vi.spyOn(ticketsApi, 'getTickets').mockResolvedValue(createPagedResult([]));

    const { unmount } = renderInbox({
      role: 'Solicitante',
      userId: 'sol-1',
      initialUrl: '/tickets',
    });

    expect(
      await screen.findByText('Aún no tienes tickets registrados'),
    ).toBeInTheDocument();
    expect(
      screen.getAllByRole('link', { name: 'Nuevo Ticket' }).length,
    ).toBeGreaterThanOrEqual(2);

    unmount();

    renderInbox({
      role: 'Solicitante',
      userId: 'sol-1',
      initialUrl: '/tickets?status=Resuelto',
    });

    expect(
      await screen.findByText(
        'No se encontraron tickets con los filtros activos',
      ),
    ).toBeInTheDocument();
  });

  it('recarga la bandeja con debounce al recibir eventos SignalR manteniendo pestaña, filtros y página', async () => {
    const signalR = createMockSignalRBus();
    const getTicketsSpy = vi
      .spyOn(ticketsApi, 'getTickets')
      .mockResolvedValue(createPagedResult([createTicketSummary()], { page: 2, totalCount: 25, totalPages: 2 }));

    renderInbox({
      role: 'Agente',
      userId: 'agent-1',
      initialUrl: '/tickets?tab=unassigned&priority=Alta&page=2',
      signalRValue: signalR.value,
    });

    await waitFor(() => {
      expect(getTicketsSpy).toHaveBeenCalledTimes(1);
    });

    vi.useFakeTimers();

    act(() => {
      signalR.emit('reconnected', undefined);
      signalR.emit('reconnected', undefined);
    });

    await act(async () => {
      vi.advanceTimersByTime(400);
      await Promise.resolve();
    });

    expect(getTicketsSpy).toHaveBeenCalledTimes(2);
    expect(getTicketsSpy).toHaveBeenLastCalledWith({
      page: 2,
      pageSize: 20,
      priority: 'Alta',
      unassignedOnly: true,
    });
  });
});
