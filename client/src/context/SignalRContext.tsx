import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr';
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import type { ReactNode } from 'react';
import { API_BASE_URL, refreshSessionSingleFlight } from '../api/httpClient';
import { getAccessToken } from '../api/tokenStorage';
import type {
  RealtimeNotificationItem,
  SignalRConnectionState,
  SignalREventMap,
  SignalREventName,
  SignalRHubEventName,
  SlaAlertTriggeredEvent,
  TicketAssignedEvent,
  TicketAttachmentUploadedEvent,
  TicketCommentAddedEvent,
  TicketCreatedEvent,
  TicketStatusChangedEvent,
  TicketUpdatedEvent,
} from '../types/realtime';
import { formatTicketStatus } from '../utils/ticketFormatting';
import { useAuth } from './useAuth';
import {
  isJwtExpiringSoon,
  JWT_EXPIRY_BUFFER_SECONDS,
  SignalRContext,
} from './useSignalR';
import type { SignalRContextValue, SignalREventListener } from './useSignalR';

const MAX_NOTIFICATIONS = 25;
const RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 30000];

const HUB_EVENT_NAMES: readonly SignalRHubEventName[] = [
  'TicketCreated',
  'TicketUpdated',
  'TicketAssigned',
  'TicketStatusChanged',
  'TicketCommentAdded',
  'TicketAttachmentUploaded',
  'SlaAlertTriggered',
];

function buildNotificationForEvent<K extends SignalRHubEventName>(
  eventName: K,
  payload: SignalREventMap[K],
  currentUserId: string,
): RealtimeNotificationItem | null {
  switch (eventName) {
    case 'TicketCreated': {
      const event = payload as TicketCreatedEvent;
      if (event.actorUserId === currentUserId) {
        return null;
      }
      return {
        id: `TicketCreated:${event.ticket.id}:${event.occurredAtUtc}:${event.ticket.rowVersion}`,
        ticketId: event.ticket.id,
        folio: event.ticket.folio,
        type: 'TicketCreated',
        message: `Nuevo ticket creado: ${event.ticket.title}`,
        severity: 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'TicketUpdated': {
      const event = payload as TicketUpdatedEvent;
      if (event.actorUserId === currentUserId) {
        return null;
      }
      return {
        id: `TicketUpdated:${event.ticket.id}:${event.occurredAtUtc}:${event.ticket.rowVersion}:${event.changedFields.join(',')}`,
        ticketId: event.ticket.id,
        folio: event.ticket.folio,
        type: 'TicketUpdated',
        message: `Ticket actualizado (${event.ticket.title})`,
        severity: 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'TicketAssigned': {
      const event = payload as TicketAssignedEvent;
      if (event.actorUserId === currentUserId) {
        return null;
      }
      const isAssignedToMe = event.assignedAgentId === currentUserId;
      return {
        id: `TicketAssigned:${event.ticket.id}:${event.occurredAtUtc}:${event.assignedAgentId}`,
        ticketId: event.ticket.id,
        folio: event.ticket.folio,
        type: 'TicketAssigned',
        message: isAssignedToMe
          ? 'Se te asignó este ticket'
          : `Asignado a ${event.ticket.assignedAgentName ?? 'un agente'}`,
        severity: 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'TicketStatusChanged': {
      const event = payload as TicketStatusChangedEvent;
      if (event.actorUserId === currentUserId) {
        return null;
      }
      const statusLabel = formatTicketStatus(event.newStatus);
      return {
        id: `TicketStatusChanged:${event.ticket.id}:${event.occurredAtUtc}:${event.previousStatus}:${event.newStatus}`,
        ticketId: event.ticket.id,
        folio: event.ticket.folio,
        type: 'TicketStatusChanged',
        message: `Estado actualizado a ${statusLabel}`,
        severity:
          event.newStatus === 'Resuelto' || event.newStatus === 'Cerrado'
            ? 'success'
            : 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'TicketCommentAdded': {
      const event = payload as TicketCommentAddedEvent;
      if (event.comment.authorId === currentUserId) {
        return null;
      }
      return {
        id: `TicketCommentAdded:${event.ticketId}:${event.comment.id}:${event.occurredAtUtc}`,
        ticketId: event.ticketId,
        folio: event.folio,
        type: 'TicketCommentAdded',
        message: event.comment.isInternalNote
          ? `Nueva nota interna de ${event.comment.authorName}`
          : `Nuevo comentario de ${event.comment.authorName}`,
        severity: event.comment.isInternalNote ? 'warning' : 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'TicketAttachmentUploaded': {
      const event = payload as TicketAttachmentUploadedEvent;
      if (event.attachment.uploadedById === currentUserId) {
        return null;
      }
      return {
        id: `TicketAttachmentUploaded:${event.ticketId}:${event.attachment.id}:${event.occurredAtUtc}`,
        ticketId: event.ticketId,
        folio: event.folio,
        type: 'TicketAttachmentUploaded',
        message: `Nuevo adjunto: ${event.attachment.fileName}`,
        severity: 'info',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }

    case 'SlaAlertTriggered': {
      const event = payload as SlaAlertTriggeredEvent;
      const isBreached = event.alertType === 'Breached';
      return {
        id: `SlaAlertTriggered:${event.ticketId}:${event.alertType}:${event.occurredAtUtc}`,
        ticketId: event.ticketId,
        folio: event.folio,
        type: 'SlaAlertTriggered',
        message: isBreached
          ? `SLA vencido en ${event.title}`
          : `SLA al ${Math.round(event.consumedPercentage)}% en ${event.title}`,
        severity: isBreached ? 'error' : 'warning',
        occurredAtUtc: event.occurredAtUtc,
        read: false,
      };
    }
  }
}

interface SignalRProviderProps {
  children: ReactNode;
}

interface ScopedConnectionState {
  userId: string | null;
  state: SignalRConnectionState;
}

interface ScopedNotificationsState {
  userId: string | null;
  items: RealtimeNotificationItem[];
}

export function SignalRProvider({ children }: SignalRProviderProps) {
  const { user, isAuthenticated } = useAuth();
  const authenticatedUserId = isAuthenticated && user ? user.id : null;

  const [scopedConnectionState, setScopedConnectionState] =
    useState<ScopedConnectionState>({
      userId: null,
      state: 'disconnected',
    });
  const [scopedNotifications, setScopedNotifications] =
    useState<ScopedNotificationsState>({
      userId: null,
      items: [],
    });

  const connectionRef = useRef<HubConnection | null>(null);
  const ticketRefCountsRef = useRef<Map<string, number>>(new Map());
  const listenersRef = useRef<
    Map<SignalREventName, Set<(payload: unknown) => void>>
  >(new Map());
  const currentUserIdRef = useRef<string | null>(null);

  useEffect(() => {
    currentUserIdRef.current = user?.id ?? null;
  }, [user?.id]);

  const connectionState: SignalRConnectionState = !authenticatedUserId
    ? 'disconnected'
    : scopedConnectionState.userId === authenticatedUserId
      ? scopedConnectionState.state
      : 'connecting';

  const notifications: RealtimeNotificationItem[] = useMemo(
    () =>
      authenticatedUserId && scopedNotifications.userId === authenticatedUserId
        ? scopedNotifications.items
        : [],
    [authenticatedUserId, scopedNotifications],
  );

  const emitEvent = useCallback(
    <K extends SignalREventName>(eventName: K, payload: SignalREventMap[K]) => {
      const handlers = listenersRef.current.get(eventName);
      if (!handlers || handlers.size === 0) {
        return;
      }

      for (const handler of Array.from(handlers)) {
        try {
          handler(payload);
        } catch {
          // Evitar que un listener individual interrumpa la propagación a otros suscriptores.
        }
      }
    },
    [],
  );

  const subscribe = useCallback(
    <K extends SignalREventName>(
      eventName: K,
      listener: SignalREventListener<K>,
    ): (() => void) => {
      let handlers = listenersRef.current.get(eventName);
      if (!handlers) {
        handlers = new Set();
        listenersRef.current.set(eventName, handlers);
      }

      const wrapped = listener as (payload: unknown) => void;
      handlers.add(wrapped);

      return () => {
        const currentHandlers = listenersRef.current.get(eventName);
        if (!currentHandlers) {
          return;
        }
        currentHandlers.delete(wrapped);
        if (currentHandlers.size === 0) {
          listenersRef.current.delete(eventName);
        }
      };
    },
    [],
  );

  const invokeJoinTicketGroup = useCallback(
    async (connection: HubConnection, ticketId: string) => {
      if (connection.state !== HubConnectionState.Connected) {
        return;
      }

      try {
        await connection.invoke('JoinTicketGroup', ticketId);
      } catch {
        // Si falla por cierre concurrente o permisos, la vista controla la recarga por REST.
      }
    },
    [],
  );

  const invokeLeaveTicketGroup = useCallback(
    async (connection: HubConnection, ticketId: string) => {
      if (connection.state !== HubConnectionState.Connected) {
        return;
      }

      try {
        await connection.invoke('LeaveTicketGroup', ticketId);
      } catch {
        // Ignorar errores al salir del grupo si el transporte ya cerró.
      }
    },
    [],
  );

  const joinTicket = useCallback(
    (ticketId: string) => {
      const normalizedId = ticketId.trim();
      if (!normalizedId) {
        return;
      }

      const currentCount = ticketRefCountsRef.current.get(normalizedId) ?? 0;
      ticketRefCountsRef.current.set(normalizedId, currentCount + 1);

      if (currentCount === 0 && connectionRef.current) {
        void invokeJoinTicketGroup(connectionRef.current, normalizedId);
      }
    },
    [invokeJoinTicketGroup],
  );

  const leaveTicket = useCallback(
    (ticketId: string) => {
      const normalizedId = ticketId.trim();
      if (!normalizedId) {
        return;
      }

      const currentCount = ticketRefCountsRef.current.get(normalizedId) ?? 0;
      if (currentCount <= 1) {
        ticketRefCountsRef.current.delete(normalizedId);
        if (currentCount === 1 && connectionRef.current) {
          void invokeLeaveTicketGroup(connectionRef.current, normalizedId);
        }
      } else {
        ticketRefCountsRef.current.set(normalizedId, currentCount - 1);
      }
    },
    [invokeLeaveTicketGroup],
  );

  const markAsRead = useCallback(
    (notificationId: string) => {
      if (!authenticatedUserId) {
        return;
      }

      setScopedNotifications((prev) => {
        if (prev.userId !== authenticatedUserId) {
          return prev;
        }
        return {
          userId: authenticatedUserId,
          items: prev.items.map((item) =>
            item.id === notificationId ? { ...item, read: true } : item,
          ),
        };
      });
    },
    [authenticatedUserId],
  );

  const markAllAsRead = useCallback(() => {
    if (!authenticatedUserId) {
      return;
    }

    setScopedNotifications((prev) => {
      if (prev.userId !== authenticatedUserId) {
        return prev;
      }
      return {
        userId: authenticatedUserId,
        items: prev.items.map((item) => ({ ...item, read: true })),
      };
    });
  }, [authenticatedUserId]);

  const clearNotifications = useCallback(() => {
    setScopedNotifications({
      userId: authenticatedUserId,
      items: [],
    });
  }, [authenticatedUserId]);

  useEffect(() => {
    if (!authenticatedUserId) {
      return;
    }

    let isDisposed = false;

    const connection = new HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}/hubs/tickets`, {
        accessTokenFactory: async () => {
          const currentToken = getAccessToken();
          if (currentToken && !isJwtExpiringSoon(currentToken, JWT_EXPIRY_BUFFER_SECONDS)) {
            return currentToken;
          }

          const refreshed = await refreshSessionSingleFlight();
          return refreshed.accessToken;
        },
      })
      .withAutomaticReconnect(RECONNECT_DELAYS_MS)
      .configureLogging(LogLevel.Warning)
      .build();

    connectionRef.current = connection;

    for (const eventName of HUB_EVENT_NAMES) {
      connection.on(eventName, (payload: SignalREventMap[typeof eventName]) => {
        if (isDisposed) {
          return;
        }

        const actorId = currentUserIdRef.current ?? authenticatedUserId;
        const notification = buildNotificationForEvent(eventName, payload, actorId);
        if (notification) {
          setScopedNotifications((prev) => {
            const existing = prev.userId === authenticatedUserId ? prev.items : [];
            if (existing.some((item) => item.id === notification.id)) {
              return prev;
            }
            return {
              userId: authenticatedUserId,
              items: [notification, ...existing].slice(0, MAX_NOTIFICATIONS),
            };
          });
        }

        emitEvent(eventName, payload);
      });
    }

    connection.onreconnecting(() => {
      if (!isDisposed) {
        setScopedConnectionState({
          userId: authenticatedUserId,
          state: 'reconnecting',
        });
      }
    });

    connection.onreconnected(() => {
      if (isDisposed) {
        return;
      }

      setScopedConnectionState({
        userId: authenticatedUserId,
        state: 'connected',
      });

      for (const activeTicketId of ticketRefCountsRef.current.keys()) {
        void invokeJoinTicketGroup(connection, activeTicketId);
      }

      emitEvent('reconnected', undefined);
    });

    connection.onclose(() => {
      if (!isDisposed) {
        setScopedConnectionState({
          userId: authenticatedUserId,
          state: 'disconnected',
        });
      }
    });

    void connection
      .start()
      .then(() => {
        if (isDisposed) {
          return;
        }

        setScopedConnectionState({
          userId: authenticatedUserId,
          state: 'connected',
        });

        for (const activeTicketId of ticketRefCountsRef.current.keys()) {
          void invokeJoinTicketGroup(connection, activeTicketId);
        }
      })
      .catch(() => {
        if (!isDisposed) {
          setScopedConnectionState({
            userId: authenticatedUserId,
            state: 'disconnected',
          });
        }
      });

    return () => {
      isDisposed = true;
      if (connectionRef.current === connection) {
        connectionRef.current = null;
      }

      for (const eventName of HUB_EVENT_NAMES) {
        connection.off(eventName);
      }

      void connection.stop().catch(() => {
        // Ignorar errores al cerrar una conexión durante desmontaje o logout.
      });
    };
  }, [authenticatedUserId, emitEvent, invokeJoinTicketGroup]);

  const unreadCount = useMemo(
    () => notifications.reduce((acc, item) => (item.read ? acc : acc + 1), 0),
    [notifications],
  );

  const value = useMemo<SignalRContextValue>(
    () => ({
      connectionState,
      notifications,
      unreadCount,
      subscribe,
      joinTicket,
      leaveTicket,
      markAsRead,
      markAllAsRead,
      clearNotifications,
    }),
    [
      connectionState,
      notifications,
      unreadCount,
      subscribe,
      joinTicket,
      leaveTicket,
      markAsRead,
      markAllAsRead,
      clearNotifications,
    ],
  );

  return (
    <SignalRContext.Provider value={value}>{children}</SignalRContext.Provider>
  );
}
