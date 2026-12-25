using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketSummaryDto(
    Guid Id,
    string Folio,
    string Title,
    TicketStatus Status,
    TicketPriority Priority,
    int CategoryId,
    string CategoryName,
    Guid RequesterId,
    string RequesterName,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    DateTime CreatedAtUtc,
    DateTime? SlaDueAtUtc,
    DateTime? SlaPausedAtUtc,
    long SlaAccumulatedPausedSeconds,
    DateTime? SlaWarningSentAtUtc,
    DateTime? SlaBreachedAtUtc,
    bool IsSlaBreached,
    SlaStatus SlaStatus,
    uint RowVersion);
