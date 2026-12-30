import type { UserRole } from './auth';

export type TicketStatus =
  | 'Nuevo'
  | 'Asignado'
  | 'EnProgreso'
  | 'EnEsperaCliente'
  | 'Resuelto'
  | 'Cerrado';

export type TicketPriority = 'Baja' | 'Media' | 'Alta' | 'Critica';

export type SlaStatus =
  | 'None'
  | 'OnTrack'
  | 'Paused'
  | 'Warning'
  | 'Breached'
  | 'Completed';

export type SlaAlertType = 'Warning80Percent' | 'Breached';

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface TicketSummaryDto {
  id: string;
  folio: string;
  title: string;
  status: TicketStatus;
  priority: TicketPriority;
  categoryId: number;
  categoryName: string;
  requesterId: string;
  requesterName: string;
  assignedAgentId: string | null;
  assignedAgentName: string | null;
  createdAtUtc: string;
  slaDueAtUtc: string | null;
  slaPausedAtUtc: string | null;
  slaAccumulatedPausedSeconds: number;
  slaWarningSentAtUtc: string | null;
  slaBreachedAtUtc: string | null;
  isSlaBreached: boolean;
  slaStatus: SlaStatus;
  rowVersion: number;
}

export interface TicketDetailDto extends TicketSummaryDto {
  description: string;
  firstResponseAtUtc: string | null;
  resolvedAtUtc: string | null;
  closedAtUtc: string | null;
}

export interface TicketHistoryDto {
  id: string;
  ticketId: string;
  changedById: string;
  changedByName: string;
  fieldName: string;
  oldValue: string | null;
  newValue: string | null;
  changedAtUtc: string;
}

export interface TicketCommentDto {
  id: string;
  ticketId: string;
  authorId: string;
  authorName: string;
  body: string;
  isInternalNote: boolean;
  createdAtUtc: string;
}

export interface TicketAttachmentDto {
  id: string;
  ticketId: string;
  uploadedById: string;
  uploadedByName: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedAtUtc: string;
}

export interface CategoryDto {
  id: number;
  name: string;
  description: string;
  isActive: boolean;
}

export interface SlaPolicyDto {
  id: number;
  priority: TicketPriority;
  firstResponseMinutes: number;
  resolutionMinutes: number;
  isActive: boolean;
}

export interface AssignableAgentDto {
  id: string;
  fullName: string;
  email: string;
  role: UserRole;
}

export interface TicketFilterParams {
  status?: TicketStatus;
  priority?: TicketPriority;
  categoryId?: number;
  assignedAgentId?: string;
  unassignedOnly?: boolean;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateTicketRequest {
  title: string;
  description: string;
  categoryId: number;
  priority: TicketPriority;
}

export interface UpdateTicketRequest {
  title: string;
  description: string;
  categoryId: number;
  priority: TicketPriority;
  rowVersion: number;
}

export interface AssignTicketRequest {
  agentId: string;
  rowVersion: number;
}

export interface ChangeTicketStatusRequest {
  targetStatus: TicketStatus;
  rowVersion: number;
}

export interface CreateTicketCommentRequest {
  body: string;
  isInternalNote?: boolean;
}
