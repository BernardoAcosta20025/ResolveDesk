using ResolveDesk.Application.DTOs.Tickets;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketCreatedEvent(
    TicketDetailDto Ticket,
    Guid ActorUserId,
    DateTime OccurredAtUtc);
