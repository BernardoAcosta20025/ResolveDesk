using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record TicketPriorityCountDto(
    TicketPriority Priority,
    int Count);
