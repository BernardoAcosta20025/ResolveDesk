namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketHistoryDto(
    Guid Id,
    Guid TicketId,
    Guid ChangedById,
    string ChangedByName,
    string FieldName,
    string? OldValue,
    string? NewValue,
    DateTime ChangedAtUtc);
