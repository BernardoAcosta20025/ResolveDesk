using Microsoft.EntityFrameworkCore;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Repositories;

public sealed class TicketCommentRepository : ITicketCommentRepository
{
    private readonly ResolveDeskDbContext _dbContext;

    public TicketCommentRepository(ResolveDeskDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<IReadOnlyList<TicketComment>> GetByTicketIdAsync(
        Guid ticketId,
        bool includeInternalNotes,
        CancellationToken cancellationToken = default)
    {
        IQueryable<TicketComment> query = _dbContext.TicketComments
            .AsNoTracking()
            .Include(c => c.Author)
            .Where(c => c.TicketId == ticketId);

        if (!includeInternalNotes)
        {
            query = query.Where(c => !c.IsInternalNote);
        }

        return await query
            .OrderBy(c => c.CreatedAtUtc)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(TicketComment comment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(comment);
        await _dbContext.TicketComments.AddAsync(comment, cancellationToken);
    }
}
