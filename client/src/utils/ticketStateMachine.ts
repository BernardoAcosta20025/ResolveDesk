import type { UserRole } from '../types/auth';
import type { TicketStatus } from '../types/tickets';

export type StatusTransitionVariant =
  | 'primary'
  | 'secondary'
  | 'warning'
  | 'success'
  | 'danger';

export interface StatusTransitionOption {
  targetStatus: TicketStatus;
  label: string;
  variant: StatusTransitionVariant;
}

interface TransitionRule {
  targetStatus: TicketStatus;
  allowOwnerRequester: boolean;
  allowAgent: boolean;
  allowAdmin: boolean;
  label: string;
  requesterLabel?: string;
  variant: StatusTransitionVariant;
}

const TRANSITION_RULES: Record<TicketStatus, readonly TransitionRule[]> = {
  Nuevo: [
    {
      targetStatus: 'EnProgreso',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Iniciar atención',
      variant: 'primary',
    },
    {
      targetStatus: 'Asignado',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Marcar como asignado',
      variant: 'secondary',
    },
    {
      targetStatus: 'Cerrado',
      allowOwnerRequester: false,
      allowAgent: false,
      allowAdmin: true,
      label: 'Cerrar ticket',
      variant: 'danger',
    },
  ],
  Asignado: [
    {
      targetStatus: 'EnProgreso',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Iniciar atención',
      variant: 'primary',
    },
    {
      targetStatus: 'EnEsperaCliente',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Solicitar info al cliente',
      variant: 'warning',
    },
    {
      targetStatus: 'Cerrado',
      allowOwnerRequester: false,
      allowAgent: false,
      allowAdmin: true,
      label: 'Cerrar ticket',
      variant: 'danger',
    },
  ],
  EnProgreso: [
    {
      targetStatus: 'EnEsperaCliente',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Solicitar info al cliente',
      variant: 'warning',
    },
    {
      targetStatus: 'Resuelto',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Resolver ticket',
      variant: 'success',
    },
  ],
  EnEsperaCliente: [
    {
      targetStatus: 'EnProgreso',
      allowOwnerRequester: true,
      allowAgent: true,
      allowAdmin: true,
      label: 'Reanudar atención',
      requesterLabel: 'Responder y reanudar',
      variant: 'primary',
    },
    {
      targetStatus: 'Resuelto',
      allowOwnerRequester: false,
      allowAgent: true,
      allowAdmin: true,
      label: 'Resolver ticket',
      variant: 'success',
    },
  ],
  Resuelto: [
    {
      targetStatus: 'Cerrado',
      allowOwnerRequester: true,
      allowAgent: true,
      allowAdmin: true,
      label: 'Confirmar cierre',
      variant: 'success',
    },
    {
      targetStatus: 'EnProgreso',
      allowOwnerRequester: true,
      allowAgent: true,
      allowAdmin: true,
      label: 'Reabrir ticket',
      variant: 'secondary',
    },
  ],
  Cerrado: [],
};

function isRuleAllowed(rule: TransitionRule, role: UserRole, isOwner: boolean): boolean {
  switch (role) {
    case 'Solicitante':
      return rule.allowOwnerRequester && isOwner;
    case 'Agente':
      return rule.allowAgent;
    case 'Administrador':
      return rule.allowAdmin;
  }
}

export function getAllowedStatusTransitions(
  currentStatus: TicketStatus,
  role: UserRole,
  isOwner: boolean,
): StatusTransitionOption[] {
  if (currentStatus === 'Cerrado') {
    return [];
  }

  return TRANSITION_RULES[currentStatus]
    .filter((rule) => isRuleAllowed(rule, role, isOwner))
    .map((rule) => ({
      targetStatus: rule.targetStatus,
      label:
        role === 'Solicitante' && rule.requesterLabel ? rule.requesterLabel : rule.label,
      variant: rule.variant,
    }));
}

export function canTransitionStatus(
  currentStatus: TicketStatus,
  targetStatus: TicketStatus,
  role: UserRole,
  isOwner: boolean,
): boolean {
  return getAllowedStatusTransitions(currentStatus, role, isOwner).some(
    (option) => option.targetStatus === targetStatus,
  );
}

export function canEditTicket(
  status: TicketStatus,
  role: UserRole,
  isOwner: boolean,
): boolean {
  if (status === 'Cerrado') {
    return false;
  }

  if (role === 'Solicitante') {
    return isOwner && status === 'Nuevo';
  }

  return role === 'Agente' || role === 'Administrador';
}

export function canAssignTicket(status: TicketStatus, role: UserRole): boolean {
  return status !== 'Cerrado' && (role === 'Agente' || role === 'Administrador');
}

export function canAddInternalNote(status: TicketStatus, role: UserRole): boolean {
  return status !== 'Cerrado' && (role === 'Agente' || role === 'Administrador');
}

export function canCommentOrAttach(status: TicketStatus): boolean {
  return status !== 'Cerrado';
}
