namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketCommentDto(
    Guid Id,
    Guid TicketId,
    Guid AuthorId,
    string AuthorName,
    string Body,
    bool IsInternalNote,
    DateTime CreatedAtUtc);
