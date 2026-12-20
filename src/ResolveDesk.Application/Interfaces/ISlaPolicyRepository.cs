using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Application.Interfaces;

public interface ISlaPolicyRepository
{
    Task<IReadOnlyList<SlaPolicy>> GetAllOrderedByPriorityAsync(CancellationToken cancellationToken = default);
    Task<SlaPolicy?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
