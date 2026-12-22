using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketCommentService
{
    Task<IReadOnlyList<TicketCommentDto>> GetByTicketIdAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketCommentDto> CreateAsync(
        Guid ticketId,
        CreateTicketCommentRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);
}
