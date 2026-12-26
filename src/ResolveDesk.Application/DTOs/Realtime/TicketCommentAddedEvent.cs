using ResolveDesk.Application.DTOs.Tickets;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketCommentAddedEvent(
    Guid TicketId,
    string Folio,
    Guid RequesterId,
    Guid? AssignedAgentId,
    TicketCommentDto Comment,
    DateTime OccurredAtUtc);
