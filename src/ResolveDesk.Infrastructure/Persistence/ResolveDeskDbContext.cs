using Microsoft.EntityFrameworkCore;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Infrastructure.Persistence.Entities;

namespace ResolveDesk.Infrastructure.Persistence;

public class ResolveDeskDbContext : DbContext
{
    public ResolveDeskDbContext(DbContextOptions<ResolveDeskDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketFolioCounter> TicketFolioCounters => Set<TicketFolioCounter>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<TicketAttachment> TicketAttachments => Set<TicketAttachment>();
    public DbSet<TicketHistory> TicketHistory => Set<TicketHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ResolveDeskDbContext).Assembly);
    }
}
