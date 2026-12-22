namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record AttachmentUploadInput(
    Stream Content,
    string FileName,
    string ContentType,
    long? DeclaredLength);
