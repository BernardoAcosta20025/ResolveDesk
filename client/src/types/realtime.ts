import type {
  SlaAlertType,
  TicketAttachmentDto,
  TicketCommentDto,
  TicketDetailDto,
  TicketPriority,
  TicketStatus,
} from './tickets';

export interface TicketCreatedEvent {
  ticket: TicketDetailDto;
  actorUserId: string;
  occurredAtUtc: string;
}

export interface TicketUpdatedEvent {
  ticket: TicketDetailDto;
  changedFields: string[];
  actorUserId: string;
  occurredAtUtc: string;
}

export interface TicketAssignedEvent {
  ticket: TicketDetailDto;
  previousAgentId: string | null;
  assignedAgentId: string;
  actorUserId: string;
  occurredAtUtc: string;
}

export interface TicketStatusChangedEvent {
  ticket: TicketDetailDto;
  previousStatus: TicketStatus;
  newStatus: TicketStatus;
  actorUserId: string;
  occurredAtUtc: string;
}

export interface TicketCommentAddedEvent {
  ticketId: string;
  folio: string;
  requesterId: string;
  assignedAgentId: string | null;
  comment: TicketCommentDto;
  occurredAtUtc: string;
}

export interface TicketAttachmentUploadedEvent {
  ticketId: string;
  folio: string;
  requesterId: string;
  assignedAgentId: string | null;
  attachment: TicketAttachmentDto;
  occurredAtUtc: string;
}

export interface SlaAlertTriggeredEvent {
  ticketId: string;
  folio: string;
  title: string;
  assignedAgentId: string | null;
  requesterId: string;
  priority: TicketPriority;
  slaDueAtUtc: string;
  alertType: SlaAlertType;
  consumedPercentage: number;
  occurredAtUtc: string;
}

export interface SignalREventMap {
  TicketCreated: TicketCreatedEvent;
  TicketUpdated: TicketUpdatedEvent;
  TicketAssigned: TicketAssignedEvent;
  TicketStatusChanged: TicketStatusChangedEvent;
  TicketCommentAdded: TicketCommentAddedEvent;
  TicketAttachmentUploaded: TicketAttachmentUploadedEvent;
  SlaAlertTriggered: SlaAlertTriggeredEvent;
  reconnected: void;
}

export type SignalRHubEventName = Exclude<keyof SignalREventMap, 'reconnected'>;

export type SignalREventName = keyof SignalREventMap;

export type SignalRConnectionState =
  | 'connected'
  | 'connecting'
  | 'reconnecting'
  | 'disconnected';

export type RealtimeNotificationSeverity = 'info' | 'warning' | 'error' | 'success';

export interface RealtimeNotificationItem {
  id: string;
  ticketId: string;
  folio: string;
  type: SignalRHubEventName;
  message: string;
  severity: RealtimeNotificationSeverity;
  occurredAtUtc: string;
  read: boolean;
}
