using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Sla;

public sealed record SlaAlertNotification(
    Guid TicketId,
    string Folio,
    string Title,
    Guid? AssignedAgentId,
    Guid RequesterId,
    TicketPriority Priority,
    DateTime SlaDueAtUtc,
    SlaAlertType AlertType,
    double ConsumedPercentage,
    DateTime OccurredAtUtc);
