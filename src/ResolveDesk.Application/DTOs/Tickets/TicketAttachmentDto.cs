namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record TicketAttachmentDto(
    Guid Id,
    Guid TicketId,
    Guid UploadedById,
    string UploadedByName,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime UploadedAtUtc);
