using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketAttachmentService
{
    Task<IReadOnlyList<TicketAttachmentDto>> GetByTicketIdAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketAttachmentDto> UploadAsync(
        Guid ticketId,
        AttachmentUploadInput input,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<AttachmentDownloadResult> DownloadAsync(
        Guid ticketId,
        Guid attachmentId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);
}
