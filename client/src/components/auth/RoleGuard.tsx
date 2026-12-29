import type { ReactNode } from 'react';
import { ArrowLeft, ShieldAlert } from 'lucide-react';
import { Link, Navigate, Outlet } from 'react-router-dom';
import { useAuth } from '../../context/useAuth';
import type { UserRole } from '../../types/auth';

interface RoleGuardProps {
  allowedRoles: readonly UserRole[];
  children?: ReactNode;
}

export function RoleGuard({ allowedRoles, children }: RoleGuardProps) {
  const { user } = useAuth();

  if (!user) {
    return <Navigate to="/login" replace />;
  }

  if (!allowedRoles.includes(user.role)) {
    return (
      <section
        aria-labelledby="forbidden-title"
        className="mx-auto flex w-full max-w-xl flex-col gap-4 rounded-default border border-border-subtle bg-surface p-6"
      >
        <div className="flex items-center gap-3">
          <span className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded-sm bg-status-sla-breached-bg text-status-sla-breached">
            <ShieldAlert className="h-5 w-5" aria-hidden="true" />
          </span>
          <div className="flex flex-col gap-0.5">
            <span className="font-mono text-mono-sm text-on-status-sla-breached-bg">
              Error 403
            </span>
            <h1 id="forbidden-title" className="text-headline-md text-on-surface">
              Acceso denegado
            </h1>
          </div>
        </div>

        <p className="text-body-md text-on-surface-subtle">
          Tu rol actual (<strong className="text-on-surface">{user.role}</strong>) no cuenta
          con permisos para acceder a esta sección.
        </p>

        <div className="pt-1">
          <Link
            to="/tickets"
            className="inline-flex items-center gap-2 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2"
          >
            <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            <span>Volver a Bandeja de Tickets</span>
          </Link>
        </div>
      </section>
    );
  }

  return children ? <>{children}</> : <Outlet />;
}
