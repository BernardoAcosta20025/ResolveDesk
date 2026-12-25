using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketDetailDto(
    Guid Id,
    string Folio,
    string Title,
    string Description,
    TicketStatus Status,
    TicketPriority Priority,
    int CategoryId,
    string CategoryName,
    Guid RequesterId,
    string RequesterName,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    DateTime CreatedAtUtc,
    DateTime? FirstResponseAtUtc,
    DateTime? ResolvedAtUtc,
    DateTime? ClosedAtUtc,
    DateTime? SlaDueAtUtc,
    DateTime? SlaPausedAtUtc,
    long SlaAccumulatedPausedSeconds,
    DateTime? SlaWarningSentAtUtc,
    DateTime? SlaBreachedAtUtc,
    bool IsSlaBreached,
    SlaStatus SlaStatus,
    uint RowVersion);
