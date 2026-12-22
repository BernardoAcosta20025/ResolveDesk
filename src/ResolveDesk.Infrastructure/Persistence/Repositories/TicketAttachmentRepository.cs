using Microsoft.EntityFrameworkCore;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Repositories;

public sealed class TicketAttachmentRepository : ITicketAttachmentRepository
{
    private readonly ResolveDeskDbContext _dbContext;

    public TicketAttachmentRepository(ResolveDeskDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<IReadOnlyList<TicketAttachment>> GetByTicketIdAsync(
        Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.TicketAttachments
            .AsNoTracking()
            .Include(a => a.UploadedBy)
            .Where(a => a.TicketId == ticketId)
            .OrderBy(a => a.UploadedAtUtc)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<TicketAttachment?> GetByIdAndTicketIdAsync(
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.TicketAttachments
            .AsNoTracking()
            .Include(a => a.UploadedBy)
            .FirstOrDefaultAsync(
                a => a.TicketId == ticketId && a.Id == attachmentId,
                cancellationToken);
    }

    public async Task AddAsync(TicketAttachment attachment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        await _dbContext.TicketAttachments.AddAsync(attachment, cancellationToken);
    }
}
