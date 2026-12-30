import { useEffect } from 'react';
import { act, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { AuthContextValue } from './useAuth';
import { AuthContext } from './useAuth';
import type { UserProfile } from '../types/auth';
import type {
  SlaAlertTriggeredEvent,
  TicketCommentAddedEvent,
  TicketCreatedEvent,
} from '../types/realtime';
import type { TicketDetailDto } from '../types/tickets';
import { useTicketSubscription } from '../hooks/useTicketSubscription';
import { SignalRProvider } from './SignalRContext';
import { isJwtExpiringSoon, useSignalR } from './useSignalR';

type HubEventHandler = (...args: unknown[]) => void;

interface MockHubConnectionState {
  url: string | null;
  accessTokenFactory: (() => string | Promise<string>) | null;
  reconnectDelays: number[] | null;
  eventHandlers: Map<string, Set<HubEventHandler>>;
  onreconnectingCallback: (() => void) | null;
  onreconnectedCallback: ((connectionId?: string) => void) | null;
  oncloseCallback: ((error?: Error) => void) | null;
  state: string;
  start: ReturnType<typeof vi.fn>;
  stop: ReturnType<typeof vi.fn>;
  invoke: ReturnType<typeof vi.fn>;
}

const mockHub: MockHubConnectionState = {
  url: null,
  accessTokenFactory: null,
  reconnectDelays: null,
  eventHandlers: new Map(),
  onreconnectingCallback: null,
  onreconnectedCallback: null,
  oncloseCallback: null,
  state: 'Disconnected',
  start: vi.fn(),
  stop: vi.fn(),
  invoke: vi.fn(),
};

vi.mock('@microsoft/signalr', () => {
  const HubConnectionState = {
    Disconnected: 'Disconnected',
    Connecting: 'Connecting',
    Connected: 'Connected',
    Disconnecting: 'Disconnecting',
    Reconnecting: 'Reconnecting',
  };

  const LogLevel = {
    Warning: 4,
  };

  class HubConnectionBuilder {
    withUrl(
      url: string,
      options?: { accessTokenFactory?: () => string | Promise<string> },
    ) {
      mockHub.url = url;
      mockHub.accessTokenFactory = options?.accessTokenFactory ?? null;
      return this;
    }

    withAutomaticReconnect(delays: number[]) {
      mockHub.reconnectDelays = delays;
      return this;
    }

    configureLogging() {
      return this;
    }

    build() {
      return {
        get state() {
          return mockHub.state;
        },
        on(eventName: string, handler: HubEventHandler) {
          let set = mockHub.eventHandlers.get(eventName);
          if (!set) {
            set = new Set();
            mockHub.eventHandlers.set(eventName, set);
          }
          set.add(handler);
        },
        off(eventName: string) {
          mockHub.eventHandlers.delete(eventName);
        },
        onreconnecting(cb: () => void) {
          mockHub.onreconnectingCallback = cb;
        },
        onreconnected(cb: (connectionId?: string) => void) {
          mockHub.onreconnectedCallback = cb;
        },
        onclose(cb: (error?: Error) => void) {
          mockHub.oncloseCallback = cb;
        },
        start: mockHub.start,
        stop: mockHub.stop,
        invoke: mockHub.invoke,
      };
    }
  }

  return {
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
  };
});

const mockGetAccessToken = vi.fn<() => string | null>();
const mockRefreshSessionSingleFlight = vi.fn();

vi.mock('../api/tokenStorage', () => ({
  getAccessToken: () => mockGetAccessToken(),
}));

vi.mock('../api/httpClient', () => ({
  API_BASE_URL: 'http://localhost:5020',
  refreshSessionSingleFlight: () => mockRefreshSessionSingleFlight(),
}));

function buildJwtWithExp(expUnixSeconds: number): string {
  const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/g, '');
  const payload = btoa(JSON.stringify({ sub: 'user-1', exp: expUnixSeconds }))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/g, '');
  return `${header}.${payload}.signature`;
}

function triggerServerEvent(eventName: string, payload: unknown) {
  const handlers = mockHub.eventHandlers.get(eventName);
  if (!handlers) {
    return;
  }
  for (const handler of handlers) {
    handler(payload);
  }
}

function createSampleTicket(overrides: Partial<TicketDetailDto> = {}): TicketDetailDto {
  return {
    id: 'ticket-100',
    folio: 'TCK-2026-0100',
    title: 'Error de red VPN',
    description: 'Detalle del incidente',
    status: 'Nuevo',
    priority: 'Alta',
    categoryId: 1,
    categoryName: 'Soporte Técnico',
    requesterId: 'user-requester',
    requesterName: 'Sofía Ramírez',
    assignedAgentId: null,
    assignedAgentName: null,
    createdAtUtc: '2026-12-29T10:00:00Z',
    firstResponseAtUtc: null,
    resolvedAtUtc: null,
    closedAtUtc: null,
    slaDueAtUtc: '2026-12-29T18:00:00Z',
    slaPausedAtUtc: null,
    slaAccumulatedPausedSeconds: 0,
    slaWarningSentAtUtc: null,
    slaBreachedAtUtc: null,
    isSlaBreached: false,
    slaStatus: 'OnTrack',
    rowVersion: 1,
    ...overrides,
  };
}

function createAuthValue(user: UserProfile | null): AuthContextValue {
  return {
    user,
    isAuthenticated: user !== null,
    isInitializing: false,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn().mockResolvedValue(undefined),
    refreshProfile: vi.fn(),
  };
}

function SignalRProbe({
  ticketIdToJoin,
  onReconnected,
}: {
  ticketIdToJoin?: string;
  onReconnected?: () => void;
}) {
  const { connectionState, unreadCount, notifications, subscribe } = useSignalR();
  useTicketSubscription(ticketIdToJoin);

  useEffect(() => {
    if (!onReconnected) {
      return;
    }
    return subscribe('reconnected', onReconnected);
  }, [onReconnected, subscribe]);

  return (
    <div>
      <span data-testid="connection-state">{connectionState}</span>
      <span data-testid="unread-count">{unreadCount}</span>
      <span data-testid="notif-count">{notifications.length}</span>
      {notifications[0] ? (
        <span data-testid="latest-notif">{notifications[0].folio}</span>
      ) : null}
    </div>
  );
}

describe('SignalRContext — JWT refresh, reconexión y notificaciones en vivo', () => {
  const agentUser: UserProfile = {
    id: 'agent-1',
    fullName: 'Laura Gómez',
    email: 'laura.gomez@resolvedesk.local',
    role: 'Agente',
    isActive: true,
    createdAtUtc: '2026-12-01T10:00:00Z',
  };

  beforeEach(() => {
    vi.clearAllMocks();
    mockHub.url = null;
    mockHub.accessTokenFactory = null;
    mockHub.reconnectDelays = null;
    mockHub.eventHandlers.clear();
    mockHub.onreconnectingCallback = null;
    mockHub.onreconnectedCallback = null;
    mockHub.oncloseCallback = null;
    mockHub.state = 'Disconnected';
    mockHub.start.mockImplementation(async () => {
      mockHub.state = 'Connected';
    });
    mockHub.stop.mockImplementation(async () => {
      mockHub.state = 'Disconnected';
    });
    mockHub.invoke.mockResolvedValue(undefined);
  });

  it('usa accessToken vigente sin refrescar y llama refreshSessionSingleFlight cuando el JWT está por vencer', async () => {
    const nowSeconds = Math.floor(Date.now() / 1000);
    const validToken = buildJwtWithExp(nowSeconds + 600);
    const expiringSoonToken = buildJwtWithExp(nowSeconds + 30);
    const refreshedToken = buildJwtWithExp(nowSeconds + 900);

    expect(isJwtExpiringSoon(validToken, 60)).toBe(false);
    expect(isJwtExpiringSoon(expiringSoonToken, 60)).toBe(true);

    mockGetAccessToken.mockReturnValue(validToken);
    mockRefreshSessionSingleFlight.mockResolvedValue({
      accessToken: refreshedToken,
      refreshToken: 'new-refresh',
    });

    render(
      <AuthContext.Provider value={createAuthValue(agentUser)}>
        <SignalRProvider>
          <SignalRProbe />
        </SignalRProvider>
      </AuthContext.Provider>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('connection-state')).toHaveTextContent('connected');
    });

    expect(mockHub.url).toBe('http://localhost:5020/hubs/tickets');
    expect(mockHub.reconnectDelays).toEqual([0, 2000, 5000, 10000, 30000]);
    expect(mockHub.accessTokenFactory).not.toBeNull();

    // Token vigente: devuelve el actual sin refrescar
    const token1 = await mockHub.accessTokenFactory!();
    expect(token1).toBe(validToken);
    expect(mockRefreshSessionSingleFlight).not.toHaveBeenCalled();

    // Token por vencer en < 60 s: invoca refreshSessionSingleFlight
    mockGetAccessToken.mockReturnValue(expiringSoonToken);
    const token2 = await mockHub.accessTokenFactory!();
    expect(token2).toBe(refreshedToken);
    expect(mockRefreshSessionSingleFlight).toHaveBeenCalledTimes(1);
  });

  it('re-suscribe automáticamente los ticketId activos en onreconnected y notifica evento interno reconnected', async () => {
    const reconnectedSpy = vi.fn();
    mockGetAccessToken.mockReturnValue(
      buildJwtWithExp(Math.floor(Date.now() / 1000) + 600),
    );

    const authValue = createAuthValue(agentUser);
    const { rerender } = render(
      <AuthContext.Provider value={authValue}>
        <SignalRProvider>
          <SignalRProbe ticketIdToJoin="ticket-abc" onReconnected={reconnectedSpy} />
        </SignalRProvider>
      </AuthContext.Provider>,
    );

    await waitFor(() => {
      expect(mockHub.invoke).toHaveBeenCalledWith('JoinTicketGroup', 'ticket-abc');
    });

    mockHub.invoke.mockClear();

    act(() => {
      mockHub.onreconnectingCallback?.();
    });
    expect(screen.getByTestId('connection-state')).toHaveTextContent('reconnecting');

    act(() => {
      mockHub.state = 'Connected';
      mockHub.onreconnectedCallback?.('conn-reconnected');
    });

    expect(screen.getByTestId('connection-state')).toHaveTextContent('connected');
    expect(mockHub.invoke).toHaveBeenCalledWith('JoinTicketGroup', 'ticket-abc');
    expect(reconnectedSpy).toHaveBeenCalled();

    rerender(
      <AuthContext.Provider value={authValue}>
        <SignalRProvider>
          <SignalRProbe ticketIdToJoin={undefined} onReconnected={reconnectedSpy} />
        </SignalRProvider>
      </AuthContext.Provider>,
    );
    expect(mockHub.invoke).toHaveBeenCalledWith('LeaveTicketGroup', 'ticket-abc');
  });

  it('ignora eventos propios, incrementa unreadCount ante eventos ajenos y notifica siempre SlaAlertTriggered', async () => {
    mockGetAccessToken.mockReturnValue(
      buildJwtWithExp(Math.floor(Date.now() / 1000) + 600),
    );

    render(
      <AuthContext.Provider value={createAuthValue(agentUser)}>
        <SignalRProvider>
          <SignalRProbe />
        </SignalRProvider>
      </AuthContext.Provider>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('connection-state')).toHaveTextContent('connected');
    });

    // Evento propio -> debe ignorarse para notificaciones
    const selfCreatedEvent: TicketCreatedEvent = {
      ticket: createSampleTicket({ folio: 'TCK-2026-0101' }),
      actorUserId: agentUser.id,
      occurredAtUtc: '2026-12-29T12:00:00Z',
    };

    act(() => {
      triggerServerEvent('TicketCreated', selfCreatedEvent);
    });
    expect(screen.getByTestId('unread-count')).toHaveTextContent('0');

    // Comentario de otro usuario -> debe incrementar unreadCount a 1
    const foreignCommentEvent: TicketCommentAddedEvent = {
      ticketId: 'ticket-100',
      folio: 'TCK-2026-0100',
      requesterId: 'user-requester',
      assignedAgentId: agentUser.id,
      comment: {
        id: 'comment-1',
        ticketId: 'ticket-100',
        authorId: 'user-requester',
        authorName: 'Sofía Ramírez',
        body: 'Adjunto captura adicional.',
        isInternalNote: false,
        createdAtUtc: '2026-12-29T12:05:00Z',
      },
      occurredAtUtc: '2026-12-29T12:05:00Z',
    };

    act(() => {
      triggerServerEvent('TicketCommentAdded', foreignCommentEvent);
    });
    expect(screen.getByTestId('unread-count')).toHaveTextContent('1');
    expect(screen.getByTestId('latest-notif')).toHaveTextContent('TCK-2026-0100');

    // Alerta SLA -> siempre debe notificar al staff e incrementar unreadCount a 2
    const slaAlertEvent: SlaAlertTriggeredEvent = {
      ticketId: 'ticket-200',
      folio: 'TCK-2026-0200',
      title: 'Caída de correo corporativo',
      assignedAgentId: agentUser.id,
      requesterId: 'user-requester',
      priority: 'Critica',
      slaDueAtUtc: '2026-12-29T12:30:00Z',
      alertType: 'Breached',
      consumedPercentage: 105,
      occurredAtUtc: '2026-12-29T12:31:00Z',
    };

    act(() => {
      triggerServerEvent('SlaAlertTriggered', slaAlertEvent);
    });
    expect(screen.getByTestId('unread-count')).toHaveTextContent('2');
    expect(screen.getByTestId('latest-notif')).toHaveTextContent('TCK-2026-0200');
  });

  it('deduplica notificaciones idénticas entregadas dos veces por grupos SignalR superpuestos', async () => {
    mockGetAccessToken.mockReturnValue(
      buildJwtWithExp(Math.floor(Date.now() / 1000) + 600),
    );

    render(
      <AuthContext.Provider value={createAuthValue(agentUser)}>
        <SignalRProvider>
          <SignalRProbe />
        </SignalRProvider>
      </AuthContext.Provider>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('connection-state')).toHaveTextContent('connected');
    });

    const duplicateCommentEvent: TicketCommentAddedEvent = {
      ticketId: 'ticket-dup-1',
      folio: 'TCK-2026-0301',
      requesterId: 'user-requester',
      assignedAgentId: agentUser.id,
      comment: {
        id: 'comment-dup-99',
        ticketId: 'ticket-dup-1',
        authorId: 'user-requester',
        authorName: 'Sofía Ramírez',
        body: 'Mensaje recibido por role:staff y ticket:{id}.',
        isInternalNote: false,
        createdAtUtc: '2026-12-29T13:00:00Z',
      },
      occurredAtUtc: '2026-12-29T13:00:00Z',
    };

    act(() => {
      triggerServerEvent('TicketCommentAdded', duplicateCommentEvent);
      triggerServerEvent('TicketCommentAdded', duplicateCommentEvent);
    });

    expect(screen.getByTestId('notif-count')).toHaveTextContent('1');
    expect(screen.getByTestId('unread-count')).toHaveTextContent('1');
  });
});
