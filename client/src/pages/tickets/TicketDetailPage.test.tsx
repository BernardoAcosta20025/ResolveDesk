import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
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
  TicketAttachmentDto,
  TicketCommentDto,
  TicketDetailDto,
  TicketHistoryDto,
} from '../../types/tickets';
import { TicketDetailPage } from './TicketDetailPage';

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

function createTicketDetail(
  overrides: Partial<TicketDetailDto> = {},
): TicketDetailDto {
  return {
    id: 'ticket-10',
    folio: 'TCK-2026-0010',
    title: 'Error de autenticación SSL en acceso remoto',
    description: 'El túnel SSL falla después del segundo factor.',
    status: 'EnProgreso',
    priority: 'Alta',
    categoryId: 1,
    categoryName: 'Soporte Técnico',
    requesterId: 'sol-1',
    requesterName: 'Sofía Ramírez',
    assignedAgentId: 'agent-1',
    assignedAgentName: 'Laura Gómez',
    createdAtUtc: '2026-12-23T09:15:00Z',
    firstResponseAtUtc: '2026-12-23T09:42:00Z',
    resolvedAtUtc: null,
    closedAtUtc: null,
    slaDueAtUtc: '2026-12-23T17:15:00Z',
    slaPausedAtUtc: null,
    slaAccumulatedPausedSeconds: 0,
    slaWarningSentAtUtc: null,
    slaBreachedAtUtc: null,
    isSlaBreached: false,
    slaStatus: 'OnTrack',
    rowVersion: 5,
    ...overrides,
  };
}

function createComment(
  overrides: Partial<TicketCommentDto> = {},
): TicketCommentDto {
  return {
    id: 'comment-1',
    ticketId: 'ticket-10',
    authorId: 'agent-1',
    authorName: 'Laura Gómez',
    body: 'Estamos revisando la cadena del certificado.',
    isInternalNote: false,
    createdAtUtc: '2026-12-23T09:42:00Z',
    ...overrides,
  };
}

function createAttachment(
  overrides: Partial<TicketAttachmentDto> = {},
): TicketAttachmentDto {
  return {
    id: 'att-1',
    ticketId: 'ticket-10',
    uploadedById: 'sol-1',
    uploadedByName: 'Sofía Ramírez',
    fileName: 'captura_error_vpn.png',
    contentType: 'image/png',
    sizeBytes: 438_272,
    uploadedAtUtc: '2026-12-23T09:16:00Z',
    ...overrides,
  };
}

function createHttpError(status: number, detail: string): AxiosError {
  const config: InternalAxiosRequestConfig = {
    headers: new AxiosHeaders(),
  };
  const response: AxiosResponse = {
    status,
    statusText: 'Error',
    headers: {},
    config,
    data: {
      status,
      title: status === 409 ? 'Conflicto de recurso' : 'Error',
      detail,
    },
  };
  return new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, null, response);
}

function createMockSignalR() {
  const listeners = new Map<SignalREventName, Set<(payload: unknown) => void>>();
  const joinTicket = vi.fn();
  const leaveTicket = vi.fn();

  const value: SignalRContextValue = {
    ...DEFAULT_SIGNALR_CONTEXT_VALUE,
    connectionState: 'connected',
    joinTicket,
    leaveTicket,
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

  return { value, emit, joinTicket, leaveTicket };
}

function renderDetailPage({
  role,
  userId,
  ticketId = 'ticket-10',
  signalRValue,
}: {
  role: UserRole;
  userId: string;
  ticketId?: string;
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
    <MemoryRouter
      initialEntries={[
        {
          pathname: `/tickets/${ticketId}`,
          state: { from: '/tickets?tab=all&page=2' },
        },
      ]}
    >
      <AuthContext.Provider value={authValue}>
        <SignalRContext.Provider
          value={signalRValue ?? DEFAULT_SIGNALR_CONTEXT_VALUE}
        >
          <Routes>
            <Route path="/tickets" element={<div>Bandeja Retorno</div>} />
            <Route path="/tickets/:id" element={<TicketDetailPage />} />
          </Routes>
        </SignalRContext.Provider>
      </AuthContext.Provider>
    </MemoryRouter>,
  );
}

describe('V6 TicketDetailPage — Detalle en vivo, RBAC, concurrencia 409 y SignalR', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(categoriesApi, 'getCategories').mockResolvedValue(SAMPLE_CATEGORIES);
    vi.spyOn(ticketsApi, 'getAssignableAgents').mockResolvedValue(SAMPLE_AGENTS);
  });

  it('renderiza detalle completo, badge SLA Pausado, título limpio de bitácora sin (ticket_history) y resolución de nombres en historial', async () => {
    const pausedTicket = createTicketDetail({
      status: 'EnEsperaCliente',
      slaStatus: 'Paused',
      slaPausedAtUtc: '2026-12-23T11:00:00Z',
      slaAccumulatedPausedSeconds: 2700,
    });

    const history: TicketHistoryDto[] = [
      {
        id: 'h-1',
        ticketId: 'ticket-10',
        changedById: 'sol-1',
        changedByName: 'Sofía Ramírez',
        fieldName: 'Status',
        oldValue: null,
        newValue: 'Nuevo',
        changedAtUtc: '2026-12-23T09:15:00Z',
      },
      {
        id: 'h-2',
        ticketId: 'ticket-10',
        changedById: 'agent-2',
        changedByName: 'Miguel Torres',
        fieldName: 'CategoryId',
        oldValue: '1',
        newValue: '2',
        changedAtUtc: '2026-12-23T09:20:00Z',
      },
      {
        id: 'h-3',
        ticketId: 'ticket-10',
        changedById: 'agent-2',
        changedByName: 'Miguel Torres',
        fieldName: 'AssignedAgentId',
        oldValue: null,
        newValue: 'agent-1',
        changedAtUtc: '2026-12-23T09:22:00Z',
      },
      {
        id: 'h-4',
        ticketId: 'ticket-10',
        changedById: 'agent-1',
        changedByName: 'Laura Gómez',
        fieldName: 'Status',
        oldValue: 'Nuevo',
        newValue: 'EnEsperaCliente',
        changedAtUtc: '2026-12-23T11:00:00Z',
      },
    ];

    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(pausedTicket);
    vi.spyOn(ticketsApi, 'getTicketComments').mockResolvedValue([createComment()]);
    vi.spyOn(ticketsApi, 'getTicketAttachments').mockResolvedValue([
      createAttachment(),
    ]);
    vi.spyOn(ticketsApi, 'getTicketHistory').mockResolvedValue(history);

    renderDetailPage({ role: 'Agente', userId: 'agent-1' });

    expect(
      await screen.findByRole('heading', {
        name: 'Error de autenticación SSL en acceso remoto',
      }),
    ).toBeInTheDocument();

    // Enlace de retorno preservando query params de V4
    expect(
      screen.getByRole('link', { name: 'Volver a Bandeja de Tickets' }),
    ).toHaveAttribute('href', '/tickets?tab=all&page=2');

    // Badge SLA Pausado y tiempo acumulado
    const slaCard = screen.getByRole('region', { name: 'Tiempos SLA' });
    expect(within(slaCard).getByText('Pausado')).toBeInTheDocument();
    expect(within(slaCard).getByText('45 min')).toBeInTheDocument();

    // Título limpio de bitácora sin "(ticket_history)"
    expect(
      screen.getByRole('heading', { name: 'Historial de cambios' }),
    ).toBeInTheDocument();
    expect(screen.queryByText(/ticket_history/i)).not.toBeInTheDocument();

    // Resolución de nombres en historial (más reciente primero)
    const historyCard = screen.getByRole('region', {
      name: 'Historial de cambios',
    });
    const listItems = within(historyCard).getAllByRole('listitem');
    expect(listItems[0]).toHaveTextContent('Nuevo → En espera de cliente');
    expect(listItems[1]).toHaveTextContent('Sin asignar → Laura Gómez');
    expect(listItems[2]).toHaveTextContent('Soporte Técnico → Accesos y Cuentas');
  });

  it('aplica RBAC: Solicitante no ve asignación ni nota interna, no consulta agentes y ve botones separados en Resuelto; Agente ve asignación y notas internas', async () => {
    const resolvedTicket = createTicketDetail({
      status: 'Resuelto',
      resolvedAtUtc: '2026-12-23T12:00:00Z',
    });

    const commentsWithInternal: TicketCommentDto[] = [
      createComment(),
      createComment({
        id: 'comment-internal',
        authorId: 'agent-2',
        authorName: 'Miguel Torres',
        body: 'Nota confidencial de infraestructura.',
        isInternalNote: true,
        createdAtUtc: '2026-12-23T10:05:00Z',
      }),
    ];

    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(resolvedTicket);
    vi.spyOn(ticketsApi, 'getTicketComments').mockResolvedValue(
      commentsWithInternal,
    );
    vi.spyOn(ticketsApi, 'getTicketAttachments').mockResolvedValue([]);
    vi.spyOn(ticketsApi, 'getTicketHistory').mockResolvedValue([]);

    // 1. Vista Solicitante dueño
    const { unmount } = renderDetailPage({
      role: 'Solicitante',
      userId: 'sol-1',
    });

    await screen.findByRole('heading', { name: resolvedTicket.title });

    expect(ticketsApi.getAssignableAgents).not.toHaveBeenCalled();
    expect(screen.queryByLabelText('Agente asignado')).not.toBeInTheDocument();
    expect(
      screen.queryByLabelText(/Marcar como Nota interna/i),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByText('Nota confidencial de infraestructura.'),
    ).not.toBeInTheDocument();

    // Botones separados para Resuelto -> Cerrado y Resuelto -> EnProgreso
    expect(
      screen.getByRole('button', { name: 'Confirmar cierre' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'Reabrir ticket' }),
    ).toBeInTheDocument();

    unmount();

    // 2. Vista Agente
    const inProgressTicket = createTicketDetail({
      status: 'EnProgreso',
      assignedAgentId: 'agent-2',
      assignedAgentName: 'Miguel Torres',
    });
    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(inProgressTicket);

    renderDetailPage({ role: 'Agente', userId: 'agent-1' });

    await screen.findByRole('heading', { name: inProgressTicket.title });

    expect(ticketsApi.getAssignableAgents).toHaveBeenCalledTimes(1);
    expect(screen.getByLabelText('Agente asignado')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Asignarme' })).toBeInTheDocument();
    expect(
      screen.getByLabelText(/Marcar como Nota interna/i),
    ).toBeInTheDocument();
    expect(screen.getByText('Nota interna — solo Staff')).toBeInTheDocument();
    expect(
      screen.getByText('Nota confidencial de infraestructura.'),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'Solicitar info al cliente' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'Resolver ticket' }),
    ).toBeInTheDocument();
  });

  it('maneja concurrencia optimista HTTP 409 mostrando banner ámbar oculto inicialmente y recargando rowVersion in-app', async () => {
    const user = userEvent.setup();
    const initialTicket = createTicketDetail({
      status: 'EnProgreso',
      rowVersion: 5,
    });
    const refreshedTicket = createTicketDetail({
      status: 'EnProgreso',
      rowVersion: 9,
    });
    const resolvedTicket = createTicketDetail({
      status: 'Resuelto',
      rowVersion: 10,
    });

    const getByIdSpy = vi
      .spyOn(ticketsApi, 'getTicketById')
      .mockResolvedValueOnce(initialTicket)
      .mockResolvedValueOnce(refreshedTicket);
    vi.spyOn(ticketsApi, 'getTicketComments').mockResolvedValue([]);
    vi.spyOn(ticketsApi, 'getTicketAttachments').mockResolvedValue([]);
    vi.spyOn(ticketsApi, 'getTicketHistory').mockResolvedValue([]);

    const changeStatusSpy = vi
      .spyOn(ticketsApi, 'changeTicketStatus')
      .mockRejectedValueOnce(
        createHttpError(
          409,
          'El ticket fue modificado por otro usuario. Recarga el registro e intenta nuevamente.',
        ),
      )
      .mockResolvedValueOnce(resolvedTicket);

    renderDetailPage({ role: 'Agente', userId: 'agent-1' });

    await screen.findByRole('heading', { name: initialTicket.title });

    // Banner 409 oculto inicialmente
    expect(
      screen.queryByRole('alert', { name: 'Conflicto de concurrencia' }),
    ).not.toBeInTheDocument();

    // Transición falla con 409 -> aparece banner ámbar
    await user.click(screen.getByRole('button', { name: 'Resolver ticket' }));
    expect(changeStatusSpy).toHaveBeenNthCalledWith(1, 'ticket-10', {
      targetStatus: 'Resuelto',
      rowVersion: 5,
    });

    const conflictBanner = await screen.findByRole('alert', {
      name: 'Conflicto de concurrencia',
    });
    expect(conflictBanner).toHaveTextContent(/Otro agente actualizó este ticket/i);

    // Clic en Recargar actualiza rowVersion in-app sin recargar el navegador
    await user.click(within(conflictBanner).getByRole('button', { name: 'Recargar' }));

    await waitFor(() => {
      expect(getByIdSpy).toHaveBeenCalledTimes(2);
    });
    expect(
      screen.queryByRole('alert', { name: 'Conflicto de concurrencia' }),
    ).not.toBeInTheDocument();

    // Reintentar usa el rowVersion actualizado (9)
    await user.click(screen.getByRole('button', { name: 'Resolver ticket' }));
    expect(changeStatusSpy).toHaveBeenNthCalledWith(2, 'ticket-10', {
      targetStatus: 'Resuelto',
      rowVersion: 9,
    });
  });

  it('valida subida y descarga autenticada de adjuntos, rechaza .log inline y bloquea controles en estado Cerrado', async () => {
    const user = userEvent.setup();
    const openTicket = createTicketDetail({ status: 'EnProgreso' });
    const existingAttachment = createAttachment();
    const uploadedAttachment = createAttachment({
      id: 'att-2',
      fileName: 'reporte.pdf',
      contentType: 'application/pdf',
      sizeBytes: 20_480,
    });

    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(openTicket);
    vi.spyOn(ticketsApi, 'getTicketComments').mockResolvedValue([]);
    vi.spyOn(ticketsApi, 'getTicketAttachments').mockResolvedValue([
      existingAttachment,
    ]);
    vi.spyOn(ticketsApi, 'getTicketHistory').mockResolvedValue([]);

    const uploadSpy = vi
      .spyOn(ticketsApi, 'uploadTicketAttachment')
      .mockResolvedValue(uploadedAttachment);
    const downloadSpy = vi
      .spyOn(ticketsApi, 'downloadTicketAttachment')
      .mockResolvedValue('captura_error_vpn.png');

    const { unmount } = renderDetailPage({ role: 'Agente', userId: 'agent-1' });

    await screen.findByText('captura_error_vpn.png');

    // Descarga autenticada vía downloadTicketAttachment
    await user.click(screen.getByRole('button', { name: 'Descargar' }));
    expect(downloadSpy).toHaveBeenCalledWith(
      'ticket-10',
      'att-1',
      'captura_error_vpn.png',
    );

    // Rechazo inline de archivo .log sin llamar a API
    const fileInput = document.getElementById(
      'detail-attachment-input',
    ) as HTMLInputElement;
    const invalidLog = new File(['log data'], 'error.log', {
      type: 'text/plain',
    });
    fireEvent.change(fileInput, { target: { files: [invalidLog] } });

    expect(await screen.findByRole('alert')).toHaveTextContent('error.log');
    expect(uploadSpy).not.toHaveBeenCalled();

    // Subida válida de PDF
    const validPdf = new File(['%PDF-1.4'], 'reporte.pdf', {
      type: 'application/pdf',
    });
    fireEvent.change(fileInput, { target: { files: [validPdf] } });

    expect(await screen.findByText('reporte.pdf')).toBeInTheDocument();
    expect(uploadSpy).toHaveBeenCalledWith('ticket-10', validPdf);

    unmount();

    // Estado Cerrado: bloquea compositor, subida y edición
    const closedTicket = createTicketDetail({
      status: 'Cerrado',
      closedAtUtc: '2026-12-23T15:00:00Z',
    });
    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(closedTicket);

    renderDetailPage({ role: 'Administrador', userId: 'agent-2' });

    await screen.findByRole('heading', { name: closedTicket.title });

    expect(
      screen.queryByRole('button', { name: 'Editar ticket' }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: 'Subir adjunto' }),
    ).not.toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Agente asignado')).toBeDisabled();
    expect(
      screen.getByText(/ticket se encuentra cerrado/i),
    ).toBeInTheDocument();
  });

  it('se suscribe al grupo SignalR del ticket, anexa comentarios deduplicados sin borrar borrador y actualiza estado/rowVersion en vivo', async () => {
    const user = userEvent.setup();
    const signalR = createMockSignalR();
    const ticket = createTicketDetail({ status: 'EnProgreso', rowVersion: 5 });

    vi.spyOn(ticketsApi, 'getTicketById').mockResolvedValue(ticket);
    vi.spyOn(ticketsApi, 'getTicketComments').mockResolvedValue([createComment()]);
    vi.spyOn(ticketsApi, 'getTicketAttachments').mockResolvedValue([]);
    vi.spyOn(ticketsApi, 'getTicketHistory').mockResolvedValue([]);

    const changeStatusSpy = vi
      .spyOn(ticketsApi, 'changeTicketStatus')
      .mockResolvedValue(
        createTicketDetail({ status: 'Cerrado', rowVersion: 9 }),
      );

    const { unmount } = renderDetailPage({
      role: 'Agente',
      userId: 'agent-1',
      signalRValue: signalR.value,
    });

    await screen.findByRole('heading', { name: ticket.title });
    expect(signalR.joinTicket).toHaveBeenCalledWith('ticket-10');

    // El usuario escribe un borrador en el textarea
    const commentBox = screen.getByRole('textbox', {
      name: /Agregar respuesta o nota/i,
    });
    await user.type(commentBox, 'Borrador en progreso que no debe borrarse');

    // Llega TicketCommentAdded duplicado por SignalR
    const liveComment = createComment({
      id: 'comment-live-1',
      authorId: 'sol-1',
      authorName: 'Sofía Ramírez',
      body: 'Acabo de reiniciar el cliente VPN.',
      createdAtUtc: '2026-12-23T10:15:00Z',
    });

    act(() => {
      signalR.emit('TicketCommentAdded', {
        ticketId: 'ticket-10',
        folio: 'TCK-2026-0010',
        requesterId: 'sol-1',
        assignedAgentId: 'agent-1',
        comment: liveComment,
        occurredAtUtc: '2026-12-23T10:15:00Z',
      });
      // Emisión duplicada con mismo id -> debe deduplicarse
      signalR.emit('TicketCommentAdded', {
        ticketId: 'ticket-10',
        folio: 'TCK-2026-0010',
        requesterId: 'sol-1',
        assignedAgentId: 'agent-1',
        comment: liveComment,
        occurredAtUtc: '2026-12-23T10:15:00Z',
      });
    });

    expect(
      screen.getAllByText('Acabo de reiniciar el cliente VPN.'),
    ).toHaveLength(1);
    expect(commentBox).toHaveValue('Borrador en progreso que no debe borrarse');

    // Llega TicketStatusChanged actualizando estado a Resuelto y rowVersion a 8
    const updatedRemoteTicket = createTicketDetail({
      status: 'Resuelto',
      resolvedAtUtc: '2026-12-23T10:20:00Z',
      rowVersion: 8,
    });

    act(() => {
      signalR.emit('TicketStatusChanged', {
        ticket: updatedRemoteTicket,
        previousStatus: 'EnProgreso',
        newStatus: 'Resuelto',
        actorUserId: 'agent-2',
        occurredAtUtc: '2026-12-23T10:20:00Z',
      });
    });

    // Ahora aparecen los botones de estado Resuelto y usan rowVersion=8
    const closeBtn = await screen.findByRole('button', {
      name: 'Confirmar cierre',
    });
    await user.click(closeBtn);

    expect(changeStatusSpy).toHaveBeenCalledWith('ticket-10', {
      targetStatus: 'Cerrado',
      rowVersion: 8,
    });

    unmount();
    expect(signalR.leaveTicket).toHaveBeenCalledWith('ticket-10');
  });
});
