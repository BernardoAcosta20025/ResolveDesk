using ResolveDesk.Application.DTOs.Tickets;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketAssignedEvent(
    TicketDetailDto Ticket,
    Guid? PreviousAgentId,
    Guid AssignedAgentId,
    Guid ActorUserId,
    DateTime OccurredAtUtc);
