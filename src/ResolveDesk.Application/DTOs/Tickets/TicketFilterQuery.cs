using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketFilterQuery(
    TicketStatus? Status = null,
    TicketPriority? Priority = null,
    int? CategoryId = null,
    Guid? AssignedAgentId = null,
    bool? UnassignedOnly = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);
