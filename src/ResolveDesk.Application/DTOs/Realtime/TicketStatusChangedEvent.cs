using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketStatusChangedEvent(
    TicketDetailDto Ticket,
    TicketStatus PreviousStatus,
    TicketStatus NewStatus,
    Guid ActorUserId,
    DateTime OccurredAtUtc);
