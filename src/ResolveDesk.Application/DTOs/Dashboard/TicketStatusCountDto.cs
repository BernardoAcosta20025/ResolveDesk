using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record TicketStatusCountDto(
    TicketStatus Status,
    int Count);
