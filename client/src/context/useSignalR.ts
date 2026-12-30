import { createContext, useContext } from 'react';
import type {
  RealtimeNotificationItem,
  SignalRConnectionState,
  SignalREventMap,
  SignalREventName,
} from '../types/realtime';

export type SignalREventListener<K extends SignalREventName> = (
  payload: SignalREventMap[K],
) => void;

export interface SignalRContextValue {
  connectionState: SignalRConnectionState;
  notifications: RealtimeNotificationItem[];
  unreadCount: number;
  subscribe: <K extends SignalREventName>(
    eventName: K,
    listener: SignalREventListener<K>,
  ) => () => void;
  joinTicket: (ticketId: string) => void;
  leaveTicket: (ticketId: string) => void;
  markAsRead: (notificationId: string) => void;
  markAllAsRead: () => void;
  clearNotifications: () => void;
}

export const JWT_EXPIRY_BUFFER_SECONDS = 60;

export function isJwtExpiringSoon(
  token: string,
  bufferSeconds: number = JWT_EXPIRY_BUFFER_SECONDS,
  nowMs: number = Date.now(),
): boolean {
  const parts = token.split('.');
  if (parts.length !== 3 || !parts[1]) {
    return true;
  }

  try {
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=');
    const decodedJson = atob(padded);
    const payload = JSON.parse(decodedJson) as { exp?: unknown };

    if (typeof payload.exp !== 'number' || !Number.isFinite(payload.exp)) {
      return true;
    }

    return payload.exp * 1000 <= nowMs + bufferSeconds * 1000;
  } catch {
    return true;
  }
}

export const DEFAULT_SIGNALR_CONTEXT_VALUE: SignalRContextValue = {
  connectionState: 'disconnected',
  notifications: [],
  unreadCount: 0,
  subscribe: () => () => {},
  joinTicket: () => {},
  leaveTicket: () => {},
  markAsRead: () => {},
  markAllAsRead: () => {},
  clearNotifications: () => {},
};

export const SignalRContext = createContext<SignalRContextValue>(
  DEFAULT_SIGNALR_CONTEXT_VALUE,
);

export function useSignalR(): SignalRContextValue {
  return useContext(SignalRContext);
}
