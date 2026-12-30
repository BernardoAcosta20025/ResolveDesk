import { useMemo } from 'react';
import { Clock, History, SlidersHorizontal, UserCheck } from 'lucide-react';
import type { UserRole } from '../../types/auth';
import type {
  AssignableAgentDto,
  CategoryDto,
  TicketDetailDto,
  TicketHistoryDto,
  TicketPriority,
  TicketStatus,
} from '../../types/tickets';
import {
  formatHistoryFieldName,
  formatTicketPriority,
  formatTicketStatus,
  formatUtcDateTime,
  formatUtcShortDateTime,
} from '../../utils/ticketFormatting';
import {
  canAssignTicket,
  getAllowedStatusTransitions,
} from '../../utils/ticketStateMachine';
import type { StatusTransitionVariant } from '../../utils/ticketStateMachine';
import { SlaStatusBadge } from './TicketBadges';

const TRANSITION_BUTTON_CLASSES: Record<StatusTransitionVariant, string> = {
  primary:
    'bg-primary text-on-primary hover:bg-primary-hover',
  secondary:
    'border border-border-subtle bg-surface text-on-surface hover:bg-surface-subtle',
  warning:
    'bg-accent text-on-accent hover:opacity-90',
  success:
    'bg-status-resolved text-on-primary hover:opacity-90',
  danger:
    'border border-status-sla-breached bg-status-sla-breached-bg text-on-status-sla-breached-bg hover:opacity-90',
};

const VALID_STATUS_SET = new Set<string>([
  'Nuevo',
  'Asignado',
  'EnProgreso',
  'EnEsperaCliente',
  'Resuelto',
  'Cerrado',
]);

const VALID_PRIORITY_SET = new Set<string>(['Baja', 'Media', 'Alta', 'Critica']);

function formatAccumulatedPausedDuration(totalSeconds: number): string {
  if (!Number.isFinite(totalSeconds) || totalSeconds <= 0) {
    return '0 min';
  }

  if (totalSeconds < 60) {
    return `${Math.round(totalSeconds)} s`;
  }

  const totalMinutes = Math.round(totalSeconds / 60);
  if (totalMinutes < 60) {
    return `${totalMinutes} min`;
  }

  const hours = Math.floor(totalMinutes / 60);
  const minutes = totalMinutes % 60;
  return minutes === 0 ? `${hours} h` : `${hours}h ${minutes}m`;
}

interface TicketManagementCardProps {
  ticket: TicketDetailDto;
  userId: string;
  userRole: UserRole;
  isOwner: boolean;
  assignableAgents: readonly AssignableAgentDto[];
  isMutating: boolean;
  onAssignAgent: (agentId: string) => void;
  onChangeStatus: (targetStatus: TicketStatus) => void;
}

export function TicketManagementCard({
  ticket,
  userId,
  userRole,
  isOwner,
  assignableAgents,
  isMutating,
  onAssignAgent,
  onChangeStatus,
}: TicketManagementCardProps) {
  const isStaff = userRole === 'Agente' || userRole === 'Administrador';
  const allowAssign = canAssignTicket(ticket.status, userRole);
  const transitions = getAllowedStatusTransitions(ticket.status, userRole, isOwner);

  const hasCurrentAgentInCatalog =
    ticket.assignedAgentId !== null &&
    assignableAgents.some((agent) => agent.id === ticket.assignedAgentId);

  const showSelfAssignButton =
    allowAssign && ticket.assignedAgentId !== userId;

  return (
    <section
      aria-labelledby="ticket-management-heading"
      className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
    >
      <div className="flex items-center gap-2 border-b border-border-light pb-3">
        <SlidersHorizontal
          className="h-4 w-4 text-on-surface-subtle"
          aria-hidden="true"
        />
        <h2
          id="ticket-management-heading"
          className="text-headline-md text-on-surface"
        >
          Gestión
        </h2>
      </div>

      {/* Bloque de asignación: exclusivamente para Agente y Administrador */}
      {isStaff ? (
        <div className="flex flex-col gap-2">
          <label
            htmlFor="ticket-assigned-agent-select"
            className="text-label-md text-on-surface-subtle"
          >
            Agente asignado
          </label>
          <select
            id="ticket-assigned-agent-select"
            disabled={!allowAssign || isMutating}
            value={ticket.assignedAgentId ?? ''}
            onChange={(event) => {
              const selectedAgentId = event.target.value;
              if (
                selectedAgentId &&
                selectedAgentId !== ticket.assignedAgentId
              ) {
                onAssignAgent(selectedAgentId);
              }
            }}
            className="w-full rounded-sm border border-border-subtle bg-surface px-3 py-2 text-body-md text-on-surface transition-colors duration-150 ease-state-change focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary disabled:cursor-not-allowed disabled:bg-surface-subtle disabled:opacity-70"
          >
            {ticket.assignedAgentId === null ? (
              <option value="" disabled>
                Sin asignar
              </option>
            ) : null}

            {ticket.assignedAgentId !== null && !hasCurrentAgentInCatalog ? (
              <option value={ticket.assignedAgentId}>
                {ticket.assignedAgentName ?? ticket.assignedAgentId}
              </option>
            ) : null}

            {assignableAgents.map((agent) => (
              <option key={agent.id} value={agent.id}>
                {agent.fullName}
              </option>
            ))}
          </select>

          {showSelfAssignButton ? (
            <button
              type="button"
              disabled={isMutating}
              onClick={() => onAssignAgent(userId)}
              className="inline-flex w-full items-center justify-center gap-1.5 rounded-sm border border-border-subtle bg-surface px-3 py-2 text-label-lg text-on-surface transition-colors duration-150 ease-state-change hover:bg-primary-soft hover:text-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
            >
              <UserCheck className="h-4 w-4" aria-hidden="true" />
              <span>Asignarme</span>
            </button>
          ) : null}
        </div>
      ) : null}

      {/* Transiciones de estado según TicketStateMachine */}
      {transitions.length > 0 ? (
        <div className="flex flex-col gap-2 pt-1">
          <span className="text-label-md text-on-surface-subtle">
            Transiciones de estado
          </span>
          {transitions.map((option) => (
            <button
              key={option.targetStatus}
              type="button"
              disabled={isMutating}
              onClick={() => onChangeStatus(option.targetStatus)}
              className={`inline-flex w-full items-center justify-center rounded-sm px-3.5 py-2 text-label-lg transition-colors duration-150 ease-state-change focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60 ${TRANSITION_BUTTON_CLASSES[option.variant]}`}
            >
              {option.label}
            </button>
          ))}
        </div>
      ) : (
        <p className="rounded-sm border border-border-light bg-surface-subtle px-3 py-2.5 text-body-sm text-on-surface-subtle">
          {ticket.status === 'Cerrado'
            ? 'Este ticket está cerrado y no admite cambios de estado ni reasignación.'
            : `Estado actual: ${formatTicketStatus(ticket.status)}. El equipo de soporte gestiona el avance de esta solicitud.`}
        </p>
      )}
    </section>
  );
}

interface TicketSlaCardProps {
  ticket: TicketDetailDto;
}

export function TicketSlaCard({ ticket }: TicketSlaCardProps) {
  const isPaused = ticket.slaStatus === 'Paused' || ticket.slaPausedAtUtc !== null;

  return (
    <section
      aria-labelledby="ticket-sla-heading"
      className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
    >
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border-light pb-3">
        <div className="flex items-center gap-2">
          <Clock
            className="h-4 w-4 text-on-surface-subtle"
            aria-hidden="true"
          />
          <h2 id="ticket-sla-heading" className="text-headline-md text-on-surface">
            Tiempos SLA
          </h2>
        </div>

        <SlaStatusBadge
          slaStatus={isPaused ? 'Paused' : ticket.slaStatus}
          label={isPaused ? 'Pausado' : undefined}
        />
      </div>

      <dl className="flex flex-col gap-2.5">
        <div className="flex items-center justify-between gap-3">
          <dt className="text-body-sm text-on-surface-muted">
            Primera respuesta
          </dt>
          <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
            {formatUtcDateTime(ticket.firstResponseAtUtc)}
          </dd>
        </div>

        <div className="flex items-center justify-between gap-3">
          <dt className="text-body-sm text-on-surface-muted">Vencimiento SLA</dt>
          <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
            {formatUtcDateTime(ticket.slaDueAtUtc)}
          </dd>
        </div>

        <div className="flex items-center justify-between gap-3">
          <dt className="text-body-sm text-on-surface-muted">Pausado desde</dt>
          <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
            {formatUtcDateTime(ticket.slaPausedAtUtc)}
          </dd>
        </div>

        {ticket.slaAccumulatedPausedSeconds > 0 ? (
          <div className="flex items-center justify-between gap-3">
            <dt className="text-body-sm text-on-surface-muted">
              Tiempo pausado acumulado
            </dt>
            <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
              {formatAccumulatedPausedDuration(ticket.slaAccumulatedPausedSeconds)}
            </dd>
          </div>
        ) : null}

        <div className="flex items-center justify-between gap-3">
          <dt className="text-body-sm text-on-surface-muted">Resuelto</dt>
          <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
            {formatUtcDateTime(ticket.resolvedAtUtc)}
          </dd>
        </div>

        <div className="flex items-center justify-between gap-3">
          <dt className="text-body-sm text-on-surface-muted">Cerrado</dt>
          <dd className="font-mono text-mono-sm tabular-nums text-on-surface">
            {formatUtcDateTime(ticket.closedAtUtc)}
          </dd>
        </div>
      </dl>
    </section>
  );
}

interface TicketHistoryCardProps {
  ticket: TicketDetailDto;
  history: readonly TicketHistoryDto[];
  categories: readonly CategoryDto[];
  assignableAgents: readonly AssignableAgentDto[];
}

export function TicketHistoryCard({
  ticket,
  history,
  categories,
  assignableAgents,
}: TicketHistoryCardProps) {
  const categoryNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const category of categories) {
      map.set(String(category.id), category.name);
    }
    if (ticket.categoryName) {
      map.set(String(ticket.categoryId), ticket.categoryName);
    }
    return map;
  }, [categories, ticket.categoryId, ticket.categoryName]);

  const agentNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const agent of assignableAgents) {
      map.set(agent.id.toLowerCase(), agent.fullName);
    }
    if (ticket.assignedAgentId && ticket.assignedAgentName) {
      map.set(ticket.assignedAgentId.toLowerCase(), ticket.assignedAgentName);
    }
    return map;
  }, [assignableAgents, ticket.assignedAgentId, ticket.assignedAgentName]);

  const orderedHistory = useMemo(() => [...history].reverse(), [history]);

  function formatHistoryValue(fieldName: string, rawValue: string | null): string {
    if (fieldName === 'AssignedAgentId') {
      if (!rawValue || rawValue.trim().length === 0) {
        return 'Sin asignar';
      }
      return (
        agentNameById.get(rawValue.trim().toLowerCase()) ?? rawValue.trim()
      );
    }

    if (!rawValue || rawValue.trim().length === 0) {
      return '—';
    }

    const trimmed = rawValue.trim();

    if (fieldName === 'Status' && VALID_STATUS_SET.has(trimmed)) {
      return formatTicketStatus(trimmed as TicketStatus);
    }

    if (fieldName === 'Priority' && VALID_PRIORITY_SET.has(trimmed)) {
      return formatTicketPriority(trimmed as TicketPriority);
    }

    if (fieldName === 'CategoryId') {
      return categoryNameById.get(trimmed) ?? trimmed;
    }

    return trimmed;
  }

  return (
    <section
      aria-labelledby="ticket-history-heading"
      className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-5 sm:p-6"
    >
      <div className="flex items-center gap-2 border-b border-border-light pb-3">
        <History
          className="h-4 w-4 text-on-surface-subtle"
          aria-hidden="true"
        />
        <h2
          id="ticket-history-heading"
          className="text-headline-md text-on-surface"
        >
          Historial de cambios
        </h2>
      </div>

      {orderedHistory.length === 0 ? (
        <p className="text-body-sm text-on-surface-muted">
          Sin movimientos registrados en la bitácora.
        </p>
      ) : (
        <ol className="flex flex-col gap-3">
          {orderedHistory.map((entry) => (
            <li
              key={entry.id}
              className="flex flex-col gap-1 border-b border-border-light pb-3 last:border-b-0 last:pb-0"
            >
              <div className="flex items-center justify-between gap-2">
                <span className="text-title-sm text-on-surface">
                  {entry.changedByName || 'Sistema'}
                </span>
                <span className="shrink-0 font-mono text-mono-sm tabular-nums text-on-surface-muted">
                  {formatUtcShortDateTime(entry.changedAtUtc)}
                </span>
              </div>

              <span className="text-body-sm text-on-surface-subtle">
                Campo:{' '}
                <strong className="font-medium text-on-surface">
                  {formatHistoryFieldName(entry.fieldName)}
                </strong>
              </span>

              <span className="break-words text-body-sm text-on-surface">
                {formatHistoryValue(entry.fieldName, entry.oldValue)} →{' '}
                {formatHistoryValue(entry.fieldName, entry.newValue)}
              </span>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
