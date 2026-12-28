using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record SlaAtRiskTicketDto(
    Guid TicketId,
    string Folio,
    string Title,
    TicketPriority Priority,
    TicketStatus Status,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    DateTime SlaDueAtUtc,
    double RemainingMinutes,
    double ConsumedPercentage,
    bool IsBreached);
