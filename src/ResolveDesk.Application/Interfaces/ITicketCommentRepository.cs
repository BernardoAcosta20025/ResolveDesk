using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketCommentRepository
{
    Task<IReadOnlyList<TicketComment>> GetByTicketIdAsync(
        Guid ticketId,
        bool includeInternalNotes,
        CancellationToken cancellationToken = default);

    Task AddAsync(TicketComment comment, CancellationToken cancellationToken = default);
}
