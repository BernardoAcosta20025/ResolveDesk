using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketAttachmentRepository
{
    Task<IReadOnlyList<TicketAttachment>> GetByTicketIdAsync(
        Guid ticketId,
        CancellationToken cancellationToken = default);

    Task<TicketAttachment?> GetByIdAndTicketIdAsync(
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task AddAsync(TicketAttachment attachment, CancellationToken cancellationToken = default);
}
