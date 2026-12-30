using Microsoft.EntityFrameworkCore;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Persistence.Repositories;

public sealed class TicketRepository : ITicketRepository
{
    private readonly ResolveDeskDbContext _dbContext;

    public TicketRepository(ResolveDeskDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task AddAsync(Ticket ticket, CancellationToken cancellationToken = default)
    {
        await _dbContext.Tickets.AddAsync(ticket, cancellationToken);
    }

    public Task<Ticket?> GetByIdAsync(
        Guid id,
        bool includeDetails = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Ticket> query = _dbContext.Tickets;

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        if (includeDetails)
        {
            query = IncludeNavigationDetails(query);
        }

        return query.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public Task<Ticket?> GetByFolioAsync(
        string folio,
        bool includeDetails = true,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Ticket> query = _dbContext.Tickets.AsNoTracking();

        if (includeDetails)
        {
            query = IncludeNavigationDetails(query);
        }

        return query.FirstOrDefaultAsync(t => t.Folio == folio, cancellationToken);
    }

    public async Task<(IReadOnlyList<Ticket> Items, int TotalCount)> GetPagedAsync(
        TicketStatus? status,
        TicketPriority? priority,
        int? categoryId,
        Guid? assignedAgentId,
        Guid? requesterId,
        string? search,
        int page,
        int pageSize,
        bool? unassignedOnly = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Ticket> query = _dbContext.Tickets.AsNoTracking();

        if (status.HasValue)
        {
            query = query.Where(t => t.Status == status.Value);
        }

        if (priority.HasValue)
        {
            query = query.Where(t => t.Priority == priority.Value);
        }

        if (categoryId.HasValue)
        {
            query = query.Where(t => t.CategoryId == categoryId.Value);
        }

        if (assignedAgentId.HasValue)
        {
            query = query.Where(t => t.AssignedAgentId == assignedAgentId.Value);
        }

        if (unassignedOnly == true)
        {
            query = query.Where(t => t.AssignedAgentId == null);
        }

        if (requesterId.HasValue)
        {
            query = query.Where(t => t.RequesterId == requesterId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLikePattern(search)}%";
            query = query.Where(t =>
                EF.Functions.ILike(t.Folio, pattern, "\\")
                || EF.Functions.ILike(t.Title, pattern, "\\"));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await IncludeNavigationDetails(query)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IReadOnlyList<TicketHistory>> GetHistoryAsync(
        Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.TicketHistory
            .AsNoTracking()
            .Include(th => th.ChangedBy)
            .Where(th => th.TicketId == ticketId)
            .OrderBy(th => th.ChangedAtUtc)
            .ThenBy(th => th.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetActiveTicketIdsForSlaMonitoringAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Tickets
            .AsNoTracking()
            .Where(t =>
                (t.Status == TicketStatus.Nuevo
                    || t.Status == TicketStatus.Asignado
                    || t.Status == TicketStatus.EnProgreso)
                && t.SlaPausedAtUtc == null
                && t.SlaDueAtUtc != null
                && (!t.IsSlaBreached || t.SlaWarningSentAtUtc == null))
            .OrderBy(t => t.SlaDueAtUtc)
            .ThenBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
    }

    public void AddHistoryEntries(IEnumerable<TicketHistory> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _dbContext.TicketHistory.AddRange(entries);
    }

    public void SetOriginalRowVersion(Ticket ticket, uint expectedRowVersion)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        _dbContext.Entry(ticket).Property(t => t.RowVersion).OriginalValue = expectedRowVersion;
    }

    private static IQueryable<Ticket> IncludeNavigationDetails(IQueryable<Ticket> query) =>
        query
            .Include(t => t.Category)
            .Include(t => t.Requester)
            .Include(t => t.AssignedAgent);

    private static string EscapeLikePattern(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
