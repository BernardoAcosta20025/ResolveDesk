import { X } from 'lucide-react';
import { Link, NavLink } from 'react-router-dom';
import { getVisibleNavigationSections } from '../../config/navigation';
import type { UserRole } from '../../types/auth';
import type { SignalRConnectionState } from '../../types/realtime';
import { ResolveDeskLogo } from '../ui/ResolveDeskLogo';

interface SidebarProps {
  userRole: UserRole;
  connectionState?: SignalRConnectionState;
  isOpen: boolean;
  onClose: () => void;
}

const CONNECTION_STATUS_META: Record<
  SignalRConnectionState,
  { dotClass: string; tooltip: string }
> = {
  connected: {
    dotClass: 'bg-status-resolved',
    tooltip: 'Tiempo real: conectado',
  },
  connecting: {
    dotClass: 'bg-accent',
    tooltip: 'Tiempo real: conectando...',
  },
  reconnecting: {
    dotClass: 'bg-accent',
    tooltip: 'Tiempo real: reconectando...',
  },
  disconnected: {
    dotClass: 'bg-status-closed',
    tooltip: 'Tiempo real: desconectado',
  },
};

export function Sidebar({
  userRole,
  connectionState = 'disconnected',
  isOpen,
  onClose,
}: SidebarProps) {
  const visibleSections = getVisibleNavigationSections(userRole);
  const connectionMeta = CONNECTION_STATUS_META[connectionState];

  return (
    <>
      {isOpen ? (
        <div
          aria-hidden="true"
          onClick={onClose}
          className="fixed inset-0 z-30 bg-navy-dark/50 lg:hidden"
        />
      ) : null}

      <aside
        aria-label="Navegación principal"
        className={`fixed inset-y-0 left-0 z-40 flex h-screen w-sidebar shrink-0 flex-col border-r border-navy-hover bg-navy-dark text-on-navy-dark transition-transform duration-200 ease-drawer-enter lg:sticky lg:top-0 lg:self-start lg:translate-x-0 ${
          isOpen ? 'translate-x-0' : '-translate-x-full'
        }`}
      >
        <div className="flex h-topbar shrink-0 items-center justify-between border-b border-navy-hover px-4">
          <Link
            to="/tickets"
            onClick={onClose}
            className="rounded-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-on-navy-dark"
          >
            <ResolveDeskLogo variant="primary-icon" size="sm" />
          </Link>

          <button
            type="button"
            onClick={onClose}
            aria-label="Cerrar menú"
            className="inline-flex h-8 w-8 items-center justify-center rounded-sm text-on-navy-dark/80 transition-colors duration-150 ease-state-change hover:bg-navy-hover hover:text-on-navy-dark focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-on-navy-dark lg:hidden"
          >
            <X className="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <nav
          aria-label="Menú por rol"
          className="flex flex-1 flex-col gap-1 overflow-y-auto px-3 py-4"
        >
          {visibleSections.map((section, index) => (
            <div
              key={section.id}
              className={
                index > 0 ? 'mt-2 border-t border-navy-hover pt-3' : undefined
              }
            >
              {section.label ? (
                <span className="mb-1.5 block px-3 text-label-sm uppercase text-on-navy-dark/50">
                  {section.label}
                </span>
              ) : null}

              <div className="flex flex-col gap-1">
                {section.items.map((item) => {
                  const Icon = item.icon;
                  return (
                    <NavLink
                      key={item.id}
                      to={item.to}
                      end={item.end}
                      onClick={onClose}
                      className={({ isActive }) =>
                        `flex items-center gap-3 rounded-sm px-3 py-2 text-label-lg transition-colors duration-150 ease-state-change focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-on-navy-dark ${
                          isActive
                            ? 'bg-navy-active text-on-navy-dark'
                            : 'text-on-navy-dark/80 hover:bg-navy-hover hover:text-on-navy-dark'
                        }`
                      }
                    >
                      <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
                      <span>{item.label}</span>
                    </NavLink>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>

        <div className="shrink-0 border-t border-navy-hover px-4 py-3">
          <div
            className="flex items-center gap-2"
            title={connectionMeta.tooltip}
            aria-label={connectionMeta.tooltip}
          >
            <span
              className={`h-2 w-2 shrink-0 rounded-full ${connectionMeta.dotClass}`}
              aria-hidden="true"
            />
            <span className="text-label-md text-on-navy-dark/70">
              Mesa operativa · v1.0
            </span>
          </div>
        </div>
      </aside>
    </>
  );
}
