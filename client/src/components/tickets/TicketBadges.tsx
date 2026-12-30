import { AlertCircle, CheckCircle2, Clock, PauseCircle } from 'lucide-react';
import type { SlaStatus, TicketPriority, TicketStatus } from '../../types/tickets';
import {
  formatSlaStatus,
  formatTicketPriority,
  formatTicketStatus,
} from '../../utils/ticketFormatting';

const STATUS_STYLE_MAP: Record<
  TicketStatus,
  { container: string; dot: string }
> = {
  Nuevo: {
    container: 'bg-status-open-bg text-on-status-open-bg',
    dot: 'bg-status-open',
  },
  Asignado: {
    container: 'bg-primary-soft text-on-primary-soft border border-border-light',
    dot: 'bg-primary',
  },
  EnProgreso: {
    container: 'bg-status-in-progress-bg text-on-status-in-progress-bg',
    dot: 'bg-status-in-progress',
  },
  EnEsperaCliente: {
    container: 'bg-status-waiting-bg text-on-status-waiting-bg',
    dot: 'bg-status-waiting',
  },
  Resuelto: {
    container: 'bg-status-resolved-bg text-on-status-resolved-bg',
    dot: 'bg-status-resolved',
  },
  Cerrado: {
    container: 'bg-status-closed-bg text-on-status-closed-bg',
    dot: 'bg-status-closed',
  },
};

const PRIORITY_STYLE_MAP: Record<TicketPriority, string> = {
  Baja: 'bg-priority-low-bg text-on-priority-low-bg',
  Media: 'bg-priority-medium-bg text-on-priority-medium-bg',
  Alta: 'bg-priority-high-bg text-on-priority-high-bg',
  Critica: 'bg-priority-critical-bg text-on-priority-critical-bg',
};

const SLA_STYLE_MAP: Record<SlaStatus, string> = {
  None: 'bg-status-closed-bg text-on-status-closed-bg',
  OnTrack: 'bg-status-resolved-bg text-on-status-resolved-bg',
  Paused: 'bg-accent-bg text-on-accent-bg',
  Warning: 'bg-priority-high-bg text-on-priority-high-bg',
  Breached: 'bg-status-sla-breached-bg text-on-status-sla-breached-bg',
  Completed: 'bg-status-resolved-bg text-on-status-resolved-bg',
};

export interface TicketStatusBadgeProps {
  status: TicketStatus;
}

export function TicketStatusBadge({ status }: TicketStatusBadgeProps) {
  const styles = STATUS_STYLE_MAP[status];
  return (
    <span
      role="status"
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-label-md ${styles.container}`}
    >
      <span
        className={`h-1.5 w-1.5 shrink-0 rounded-full ${styles.dot}`}
        aria-hidden="true"
      />
      <span>{formatTicketStatus(status)}</span>
    </span>
  );
}

export interface TicketPriorityBadgeProps {
  priority: TicketPriority;
}

export function TicketPriorityBadge({ priority }: TicketPriorityBadgeProps) {
  return (
    <span
      className={`inline-flex items-center rounded-sm px-2 py-0.5 text-label-md ${PRIORITY_STYLE_MAP[priority]}`}
    >
      {formatTicketPriority(priority)}
    </span>
  );
}

export interface SlaStatusBadgeProps {
  slaStatus: SlaStatus;
  label?: string;
}

export function SlaStatusBadge({ slaStatus, label }: SlaStatusBadgeProps) {
  const text = label ?? formatSlaStatus(slaStatus);

  return (
    <span
      role="status"
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-label-md tabular-nums ${SLA_STYLE_MAP[slaStatus]}`}
    >
      {slaStatus === 'Breached' ? (
        <AlertCircle className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      ) : slaStatus === 'Paused' ? (
        <PauseCircle className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      ) : slaStatus === 'Completed' || slaStatus === 'OnTrack' ? (
        <CheckCircle2 className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      ) : (
        <Clock className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      )}
      <span>{text}</span>
    </span>
  );
}
