using ResolveDesk.Application.DTOs.Tickets;

namespace ResolveDesk.Application.DTOs.Realtime;

public sealed record TicketUpdatedEvent(
    TicketDetailDto Ticket,
    IReadOnlyList<string> ChangedFields,
    Guid ActorUserId,
    DateTime OccurredAtUtc);
