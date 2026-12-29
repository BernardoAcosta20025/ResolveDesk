using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketRepository
{
    Task AddAsync(Ticket ticket, CancellationToken cancellationToken = default);

    Task<Ticket?> GetByIdAsync(
        Guid id,
        bool includeDetails = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<Ticket?> GetByFolioAsync(
        string folio,
        bool includeDetails = true,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Ticket> Items, int TotalCount)> GetPagedAsync(
        TicketStatus? status,
        TicketPriority? priority,
        int? categoryId,
        Guid? assignedAgentId,
        Guid? requesterId,
        string? search,
        int page,
        int pageSize,
        bool? unassignedOnly = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TicketHistory>> GetHistoryAsync(
        Guid ticketId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetActiveTicketIdsForSlaMonitoringAsync(
        CancellationToken cancellationToken = default);

    void AddHistoryEntries(IEnumerable<TicketHistory> entries);

    void SetOriginalRowVersion(Ticket ticket, uint expectedRowVersion);
}
