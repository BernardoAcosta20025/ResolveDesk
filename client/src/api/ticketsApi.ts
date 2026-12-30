import type {
  AssignableAgentDto,
  AssignTicketRequest,
  ChangeTicketStatusRequest,
  CreateTicketCommentRequest,
  CreateTicketRequest,
  PagedResult,
  TicketAttachmentDto,
  TicketCommentDto,
  TicketDetailDto,
  TicketFilterParams,
  TicketHistoryDto,
  TicketSummaryDto,
  UpdateTicketRequest,
} from '../types/tickets';
import { httpClient } from './httpClient';

function sanitizeFilterParams(params?: TicketFilterParams): Record<string, string | number | boolean> {
  if (!params) {
    return {};
  }

  const query: Record<string, string | number | boolean> = {};

  if (params.status) {
    query.status = params.status;
  }

  if (params.priority) {
    query.priority = params.priority;
  }

  if (typeof params.categoryId === 'number' && params.categoryId > 0) {
    query.categoryId = params.categoryId;
  }

  if (params.assignedAgentId && params.assignedAgentId.trim().length > 0) {
    query.assignedAgentId = params.assignedAgentId.trim();
  }

  if (params.unassignedOnly === true) {
    query.unassignedOnly = true;
  }

  if (params.search && params.search.trim().length > 0) {
    query.search = params.search.trim();
  }

  if (typeof params.page === 'number' && params.page >= 1) {
    query.page = params.page;
  }

  if (typeof params.pageSize === 'number' && params.pageSize >= 1) {
    query.pageSize = params.pageSize;
  }

  return query;
}

function extractFileNameFromContentDisposition(
  headerValue: string | undefined,
  fallbackFileName: string,
): string {
  if (!headerValue) {
    return fallbackFileName;
  }

  const utf8Match = /filename\*\s*=\s*UTF-8''([^;\r\n]+)/i.exec(headerValue);
  if (utf8Match?.[1]) {
    try {
      const decoded = decodeURIComponent(utf8Match[1].trim());
      if (decoded.length > 0) {
        return decoded;
      }
    } catch {
      // Continuar con fallback de filename ASCII.
    }
  }

  const asciiMatch = /filename\s*=\s*"?([^";\r\n]+)"?/i.exec(headerValue);
  if (asciiMatch?.[1] && asciiMatch[1].trim().length > 0) {
    return asciiMatch[1].trim();
  }

  return fallbackFileName;
}

export const ticketsApi = {
  async getTickets(params?: TicketFilterParams): Promise<PagedResult<TicketSummaryDto>> {
    const { data } = await httpClient.get<PagedResult<TicketSummaryDto>>('/api/tickets', {
      params: sanitizeFilterParams(params),
    });
    return data;
  },

  async getTicketById(id: string): Promise<TicketDetailDto> {
    const { data } = await httpClient.get<TicketDetailDto>(`/api/tickets/${id}`);
    return data;
  },

  async getTicketByFolio(folio: string): Promise<TicketDetailDto> {
    const { data } = await httpClient.get<TicketDetailDto>(
      `/api/tickets/by-folio/${encodeURIComponent(folio.trim())}`,
    );
    return data;
  },

  async getTicketHistory(id: string): Promise<TicketHistoryDto[]> {
    const { data } = await httpClient.get<TicketHistoryDto[]>(`/api/tickets/${id}/history`);
    return data;
  },

  async createTicket(payload: CreateTicketRequest): Promise<TicketDetailDto> {
    const { data } = await httpClient.post<TicketDetailDto>('/api/tickets', payload);
    return data;
  },

  async updateTicket(id: string, payload: UpdateTicketRequest): Promise<TicketDetailDto> {
    const { data } = await httpClient.put<TicketDetailDto>(`/api/tickets/${id}`, payload);
    return data;
  },

  async assignTicket(id: string, payload: AssignTicketRequest): Promise<TicketDetailDto> {
    const { data } = await httpClient.patch<TicketDetailDto>(`/api/tickets/${id}/assign`, payload);
    return data;
  },

  async changeTicketStatus(
    id: string,
    payload: ChangeTicketStatusRequest,
  ): Promise<TicketDetailDto> {
    const { data } = await httpClient.patch<TicketDetailDto>(`/api/tickets/${id}/status`, payload);
    return data;
  },

  async getAssignableAgents(): Promise<AssignableAgentDto[]> {
    const { data } = await httpClient.get<AssignableAgentDto[]>('/api/tickets/assignable-agents');
    return data;
  },

  async getTicketComments(ticketId: string): Promise<TicketCommentDto[]> {
    const { data } = await httpClient.get<TicketCommentDto[]>(`/api/tickets/${ticketId}/comments`);
    return data;
  },

  async createTicketComment(
    ticketId: string,
    payload: CreateTicketCommentRequest,
  ): Promise<TicketCommentDto> {
    const { data } = await httpClient.post<TicketCommentDto>(
      `/api/tickets/${ticketId}/comments`,
      payload,
    );
    return data;
  },

  async getTicketAttachments(ticketId: string): Promise<TicketAttachmentDto[]> {
    const { data } = await httpClient.get<TicketAttachmentDto[]>(
      `/api/tickets/${ticketId}/attachments`,
    );
    return data;
  },

  async uploadTicketAttachment(ticketId: string, file: File): Promise<TicketAttachmentDto> {
    const formData = new FormData();
    formData.append('file', file);

    const { data } = await httpClient.post<TicketAttachmentDto>(
      `/api/tickets/${ticketId}/attachments`,
      formData,
    );
    return data;
  },

  async downloadTicketAttachment(
    ticketId: string,
    attachmentId: string,
    fallbackFileName: string,
  ): Promise<string> {
    const response = await httpClient.get<Blob>(
      `/api/tickets/${ticketId}/attachments/${attachmentId}/download`,
      {
        responseType: 'blob',
      },
    );

    const contentDisposition = response.headers['content-disposition'] as string | undefined;
    const resolvedFileName = extractFileNameFromContentDisposition(
      contentDisposition,
      fallbackFileName,
    );

    const blobUrl = URL.createObjectURL(response.data);
    try {
      const link = document.createElement('a');
      link.href = blobUrl;
      link.download = resolvedFileName;
      link.rel = 'noopener noreferrer';
      document.body.appendChild(link);
      link.click();
      link.remove();
    } finally {
      URL.revokeObjectURL(blobUrl);
    }

    return resolvedFileName;
  },
};
