import { useEffect, useRef, useState } from 'react';
import { Bell, ChevronDown, LogOut, Menu, Shield, User } from 'lucide-react';
import { Link } from 'react-router-dom';
import type { UserProfile } from '../../types/auth';
import type {
  RealtimeNotificationItem,
  RealtimeNotificationSeverity,
} from '../../types/realtime';
import { formatUtcShortDateTime } from '../../utils/ticketFormatting';

interface TopbarProps {
  title: string;
  user: UserProfile;
  notifications?: readonly RealtimeNotificationItem[];
  unreadCount?: number;
  onMarkAsRead?: (notificationId: string) => void;
  onMarkAllAsRead?: () => void;
  onOpenSidebar: () => void;
  onLogout: () => Promise<void>;
}

const SEVERITY_DOT_CLASS: Record<RealtimeNotificationSeverity, string> = {
  info: 'bg-primary',
  warning: 'bg-accent',
  error: 'bg-status-sla-breached',
  success: 'bg-status-resolved',
};

const SEVERITY_FOLIO_CLASS: Record<RealtimeNotificationSeverity, string> = {
  info: 'text-primary',
  warning: 'text-on-accent-bg',
  error: 'text-status-sla-breached',
  success: 'text-on-status-resolved-bg',
};

function getInitials(fullName: string): string {
  const parts = fullName
    .trim()
    .split(/\s+/)
    .filter((part) => part.length > 0);

  if (parts.length === 0) {
    return 'RD';
  }

  if (parts.length === 1) {
    return parts[0].slice(0, 2).toUpperCase();
  }

  return `${parts[0][0] ?? ''}${parts[parts.length - 1][0] ?? ''}`.toUpperCase();
}

export function Topbar({
  title,
  user,
  notifications = [],
  unreadCount = 0,
  onMarkAsRead,
  onMarkAllAsRead,
  onOpenSidebar,
  onLogout,
}: TopbarProps) {
  const [isNotifOpen, setIsNotifOpen] = useState(false);
  const [isUserMenuOpen, setIsUserMenuOpen] = useState(false);
  const [isLoggingOut, setIsLoggingOut] = useState(false);

  const notifContainerRef = useRef<HTMLDivElement | null>(null);
  const userMenuContainerRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    function handlePointerDown(event: MouseEvent) {
      const target = event.target as Node | null;
      if (
        notifContainerRef.current &&
        target &&
        !notifContainerRef.current.contains(target)
      ) {
        setIsNotifOpen(false);
      }

      if (
        userMenuContainerRef.current &&
        target &&
        !userMenuContainerRef.current.contains(target)
      ) {
        setIsUserMenuOpen(false);
      }
    }

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setIsNotifOpen(false);
        setIsUserMenuOpen(false);
      }
    }

    document.addEventListener('mousedown', handlePointerDown);
    document.addEventListener('keydown', handleKeyDown);

    return () => {
      document.removeEventListener('mousedown', handlePointerDown);
      document.removeEventListener('keydown', handleKeyDown);
    };
  }, []);

  async function handleLogoutClick() {
    setIsLoggingOut(true);
    setIsUserMenuOpen(false);
    await onLogout();
  }

  const initials = getInitials(user.fullName);

  return (
    <header className="sticky top-0 z-20 flex h-topbar shrink-0 items-center justify-between gap-4 border-b border-border-subtle bg-surface px-4 lg:px-6">
      <div className="flex min-w-0 items-center gap-3">
        <button
          type="button"
          onClick={onOpenSidebar}
          aria-label="Abrir menú"
          className="inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-sm border border-border-subtle bg-surface text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary lg:hidden"
        >
          <Menu className="h-5 w-5" aria-hidden="true" />
        </button>

        <span className="truncate text-title-sm text-on-surface">{title}</span>
      </div>

      <div className="flex items-center gap-3 lg:gap-4">
        <div ref={notifContainerRef} className="relative">
          <button
            type="button"
            onClick={() => {
              setIsNotifOpen((prev) => !prev);
              setIsUserMenuOpen(false);
            }}
            aria-label={
              unreadCount > 0
                ? `Notificaciones, ${unreadCount} sin leer`
                : 'Notificaciones'
            }
            aria-expanded={isNotifOpen}
            aria-haspopup="dialog"
            className="relative inline-flex h-10 w-10 items-center justify-center rounded-sm border border-border-light bg-surface text-on-surface-subtle transition-colors duration-150 ease-state-change hover:bg-surface-subtle hover:text-on-surface focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
          >
            <Bell className="h-5 w-5" aria-hidden="true" />
            {unreadCount > 0 ? (
              <span
                aria-hidden="true"
                className="absolute -right-1 -top-1 inline-flex h-5 min-w-5 items-center justify-center rounded-full bg-status-sla-breached px-1 text-label-sm tabular-nums text-on-primary"
              >
                {unreadCount}
              </span>
            ) : null}
          </button>

          {isNotifOpen ? (
            <div
              role="dialog"
              aria-label="Notificaciones"
              className="absolute right-0 z-30 mt-2 w-80 rounded-default border border-border-subtle bg-surface"
            >
              <div className="flex items-center justify-between gap-2 border-b border-border-light px-4 py-3">
                <div className="flex items-center gap-2">
                  <span className="text-title-sm text-on-surface">
                    Notificaciones
                  </span>
                  <span className="text-label-md tabular-nums text-primary">
                    {unreadCount} nuevas
                  </span>
                </div>

                {unreadCount > 0 && onMarkAllAsRead ? (
                  <button
                    type="button"
                    onClick={() => onMarkAllAsRead()}
                    className="rounded-sm px-1.5 py-0.5 text-label-md text-primary transition-colors duration-150 ease-state-change hover:bg-primary-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                  >
                    Marcar todas como leídas
                  </button>
                ) : null}
              </div>

              {notifications.length === 0 ? (
                <div className="px-4 py-5 text-center">
                  <p className="text-body-sm text-on-surface-subtle">
                    Sin notificaciones por el momento.
                  </p>
                  <p className="mt-1 text-label-md text-on-surface-muted">
                    Las alertas en tiempo real de{' '}
                    <span className="font-mono text-mono-sm text-on-surface-subtle">
                      /hubs/tickets
                    </span>{' '}
                    aparecerán aquí.
                  </p>
                </div>
              ) : (
                <ul className="max-h-80 divide-y divide-border-light overflow-x-hidden overflow-y-auto">
                  {notifications.map((item) => (
                    <li key={item.id} className="min-w-0">
                      <Link
                        to={`/tickets/${item.ticketId}`}
                        onClick={() => {
                          onMarkAsRead?.(item.id);
                          setIsNotifOpen(false);
                        }}
                        className={`flex min-w-0 items-start gap-2.5 px-4 py-3 transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-primary ${
                          item.read ? 'bg-surface' : 'bg-primary-soft/40'
                        }`}
                      >
                        <span
                          aria-hidden="true"
                          className={`mt-1.5 h-2 w-2 shrink-0 rounded-full ${SEVERITY_DOT_CLASS[item.severity]}`}
                        />
                        <div className="min-w-0 flex-1">
                          <div className="flex min-w-0 items-center justify-between gap-2">
                            <span
                              className={`min-w-0 truncate font-mono text-mono-sm tabular-nums ${SEVERITY_FOLIO_CLASS[item.severity]}`}
                            >
                              {item.folio}
                            </span>
                            <span className="shrink-0 font-mono text-mono-sm tabular-nums text-on-surface-muted">
                              {formatUtcShortDateTime(item.occurredAtUtc)}
                            </span>
                          </div>
                          <p className="mt-0.5 break-words [overflow-wrap:anywhere] text-body-sm text-on-surface">
                            {item.message}
                          </p>
                        </div>
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          ) : null}
        </div>

        <span className="hidden items-center gap-1.5 rounded-full border border-border-light bg-primary-soft px-2.5 py-1 text-on-primary-soft sm:inline-flex">
          <Shield className="h-3.5 w-3.5 text-primary" aria-hidden="true" />
          <span className="text-label-md">{user.role}</span>
        </span>

        <div ref={userMenuContainerRef} className="relative">
          <button
            type="button"
            onClick={() => {
              setIsUserMenuOpen((prev) => !prev);
              setIsNotifOpen(false);
            }}
            aria-expanded={isUserMenuOpen}
            aria-haspopup="menu"
            className="flex items-center gap-2 rounded-sm py-1 pl-1 pr-2 transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
          >
            <span className="inline-flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-primary text-label-md text-on-primary">
              {initials}
            </span>
            <span className="hidden text-label-lg text-on-surface md:inline">
              {user.fullName}
            </span>
            <ChevronDown
              className="h-4 w-4 text-on-surface-muted"
              aria-hidden="true"
            />
          </button>

          {isUserMenuOpen ? (
            <div
              role="menu"
              aria-label="Menú de usuario"
              className="absolute right-0 z-30 mt-2 w-48 rounded-default border border-border-subtle bg-surface py-1"
            >
              <Link
                to="/profile"
                role="menuitem"
                onClick={() => setIsUserMenuOpen(false)}
                className="flex items-center gap-2 px-4 py-2 text-body-sm text-on-surface transition-colors duration-150 ease-state-change hover:bg-surface-subtle"
              >
                <User
                  className="h-4 w-4 text-on-surface-subtle"
                  aria-hidden="true"
                />
                <span>Perfil</span>
              </Link>

              <div className="my-1 border-t border-border-light" />

              <button
                type="button"
                role="menuitem"
                disabled={isLoggingOut}
                onClick={() => void handleLogoutClick()}
                className="flex w-full items-center gap-2 px-4 py-2 text-left text-body-sm text-status-sla-breached transition-colors duration-150 ease-state-change hover:bg-surface-subtle disabled:cursor-not-allowed disabled:opacity-60"
              >
                <LogOut className="h-4 w-4" aria-hidden="true" />
                <span>Cerrar sesión</span>
              </button>
            </div>
          ) : null}
        </div>
      </div>
    </header>
  );
}
