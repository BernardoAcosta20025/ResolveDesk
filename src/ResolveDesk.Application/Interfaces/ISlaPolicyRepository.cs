using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface ISlaPolicyRepository
{
    Task<IReadOnlyList<SlaPolicy>> GetAllOrderedByPriorityAsync(CancellationToken cancellationToken = default);
    Task<SlaPolicy?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<SlaPolicy?> GetActiveByPriorityAsync(TicketPriority priority, CancellationToken cancellationToken = default);
}
