import type {
  SlaStatus,
  TicketPriority,
  TicketStatus,
  TicketSummaryDto,
} from '../types/tickets';

export const TICKET_STATUS_LABELS: Record<TicketStatus, string> = {
  Nuevo: 'Nuevo',
  Asignado: 'Asignado',
  EnProgreso: 'En progreso',
  EnEsperaCliente: 'En espera de cliente',
  Resuelto: 'Resuelto',
  Cerrado: 'Cerrado',
};

export const TICKET_PRIORITY_LABELS: Record<TicketPriority, string> = {
  Baja: 'Baja',
  Media: 'Media',
  Alta: 'Alta',
  Critica: 'Crítica',
};

export const SLA_STATUS_LABELS: Record<SlaStatus, string> = {
  None: 'Sin SLA',
  OnTrack: 'En tiempo',
  Paused: 'Pausado',
  Warning: 'Por vencer',
  Breached: 'Vencido',
  Completed: 'Completado',
};

export const HISTORY_FIELD_LABELS: Record<string, string> = {
  Status: 'Estado',
  Title: 'Título',
  Description: 'Descripción',
  CategoryId: 'Categoría',
  Priority: 'Prioridad',
  AssignedAgentId: 'Agente asignado',
};

export function formatTicketStatus(status: TicketStatus): string {
  return TICKET_STATUS_LABELS[status];
}

export function formatTicketPriority(priority: TicketPriority): string {
  return TICKET_PRIORITY_LABELS[priority];
}

export function formatSlaStatus(slaStatus: SlaStatus): string {
  return SLA_STATUS_LABELS[slaStatus];
}

export function formatHistoryFieldName(fieldName: string): string {
  return HISTORY_FIELD_LABELS[fieldName] ?? fieldName;
}

function padTwoDigits(value: number): string {
  return String(value).padStart(2, '0');
}

export function formatUtcDateTime(isoUtc: string | null | undefined): string {
  if (!isoUtc) {
    return '—';
  }

  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const day = padTwoDigits(parsed.getUTCDate());
  const month = padTwoDigits(parsed.getUTCMonth() + 1);
  const year = parsed.getUTCFullYear();
  const hours = padTwoDigits(parsed.getUTCHours());
  const minutes = padTwoDigits(parsed.getUTCMinutes());

  return `${day}/${month}/${year} ${hours}:${minutes} UTC`;
}

export function formatUtcShortDateTime(isoUtc: string | null | undefined): string {
  if (!isoUtc) {
    return '—';
  }

  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const day = padTwoDigits(parsed.getUTCDate());
  const month = padTwoDigits(parsed.getUTCMonth() + 1);
  const hours = padTwoDigits(parsed.getUTCHours());
  const minutes = padTwoDigits(parsed.getUTCMinutes());

  return `${day}/${month} ${hours}:${minutes} UTC`;
}

export function formatFileSize(sizeBytes: number): string {
  if (!Number.isFinite(sizeBytes) || sizeBytes <= 0) {
    return '0 KB';
  }

  const megabyte = 1024 * 1024;
  if (sizeBytes >= megabyte) {
    const mb = sizeBytes / megabyte;
    return `${mb.toFixed(mb >= 10 ? 1 : 2)} MB`;
  }

  const kb = Math.max(1, Math.round(sizeBytes / 1024));
  return `${kb} KB`;
}

export function formatSlaPolicyDuration(minutes: number): string {
  if (!Number.isFinite(minutes) || minutes <= 0) {
    return '0 min';
  }

  const totalMinutes = Math.round(minutes);
  if (totalMinutes < 60) {
    return `${totalMinutes} min`;
  }

  const hours = Math.floor(totalMinutes / 60);
  const remainingMinutes = totalMinutes % 60;

  if (remainingMinutes === 0) {
    return `${hours} ${hours === 1 ? 'hora' : 'horas'} corridas (UTC)`;
  }

  return `${hours}h ${remainingMinutes}m (tiempo corrido UTC)`;
}

function formatDurationCompact(totalMs: number): string {
  const absMinutes = Math.floor(Math.abs(totalMs) / 60_000);
  if (absMinutes < 1) {
    return '< 1m';
  }

  const days = Math.floor(absMinutes / (60 * 24));
  const hours = Math.floor((absMinutes % (60 * 24)) / 60);
  const minutes = absMinutes % 60;

  if (days > 0) {
    return hours > 0 ? `${days}d ${hours}h` : `${days}d`;
  }

  if (hours > 0) {
    return `${hours}h ${padTwoDigits(minutes)}m`;
  }

  return `${minutes}m`;
}

export function formatSlaSummary(
  ticket: Pick<
    TicketSummaryDto,
    'slaStatus' | 'slaDueAtUtc' | 'slaPausedAtUtc' | 'status' | 'isSlaBreached'
  >,
  nowMs: number = Date.now(),
): string {
  if (ticket.slaStatus === 'None' || !ticket.slaDueAtUtc) {
    return 'Sin SLA';
  }

  if (ticket.slaStatus === 'Completed') {
    return ticket.status === 'Cerrado' ? 'Cerrado en plazo' : 'Cumplido';
  }

  const dueMs = new Date(ticket.slaDueAtUtc).getTime();
  if (Number.isNaN(dueMs)) {
    return formatSlaStatus(ticket.slaStatus);
  }

  if (ticket.slaStatus === 'Paused') {
    const referenceMs = ticket.slaPausedAtUtc
      ? new Date(ticket.slaPausedAtUtc).getTime()
      : nowMs;
    const remainingMs = dueMs - (Number.isNaN(referenceMs) ? nowMs : referenceMs);
    return remainingMs > 0
      ? `Pausado (${formatDurationCompact(remainingMs)})`
      : 'Pausado';
  }

  const diffMs = dueMs - nowMs;
  if (ticket.slaStatus === 'Breached' || ticket.isSlaBreached || diffMs < 0) {
    return `Vencido (-${formatDurationCompact(diffMs)})`;
  }

  if (ticket.slaStatus === 'Warning') {
    return `Por vencer (${formatDurationCompact(diffMs)})`;
  }

  return `Restante: ${formatDurationCompact(diffMs)}`;
}
