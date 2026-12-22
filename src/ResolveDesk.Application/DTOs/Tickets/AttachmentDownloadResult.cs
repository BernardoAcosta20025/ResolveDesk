namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record AttachmentDownloadResult(
    Stream Content,
    string FileName,
    string ContentType,
    long SizeBytes);
