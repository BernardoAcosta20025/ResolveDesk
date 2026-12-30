using ResolveDesk.Application.DTOs.Common;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketService
{
    Task<TicketDetailDto> CreateAsync(
        CreateTicketRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    Task<PagedResult<TicketSummaryDto>> GetPagedAsync(
        TicketFilterQuery query,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketDetailDto> GetByIdAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketDetailDto> GetByFolioAsync(
        string folio,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TicketHistoryDto>> GetHistoryAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task EnsureCanAccessTicketAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketDetailDto> UpdateAsync(
        Guid ticketId,
        UpdateTicketRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<TicketDetailDto> AssignAsync(
        Guid ticketId,
        AssignTicketRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssignableAgentDto>> GetAssignableAgentsAsync(
        CancellationToken cancellationToken = default);

    Task<TicketDetailDto> ChangeStatusAsync(
        Guid ticketId,
        ChangeTicketStatusRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default);
}
