using ResolveDesk.Application.DTOs.Tickets;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketAttachmentUploadedEvent(
    Guid TicketId,
    string Folio,
    Guid RequesterId,
    Guid? AssignedAgentId,
    TicketAttachmentDto Attachment,
    DateTime OccurredAtUtc);
