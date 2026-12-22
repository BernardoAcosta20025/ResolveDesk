using Microsoft.EntityFrameworkCore;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Persistence.Repositories;

public sealed class SlaPolicyRepository : ISlaPolicyRepository
{
    private readonly ResolveDeskDbContext _dbContext;

    public SlaPolicyRepository(ResolveDeskDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<IReadOnlyList<SlaPolicy>> GetAllOrderedByPriorityAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.SlaPolicies
            .AsNoTracking()
            .OrderBy(s => s.Priority)
            .ToListAsync(cancellationToken);
    }

    public Task<SlaPolicy?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return _dbContext.SlaPolicies.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public Task<SlaPolicy?> GetActiveByPriorityAsync(
        TicketPriority priority,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.SlaPolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Priority == priority && s.IsActive, cancellationToken);
    }
}
