using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets", t =>
        {
            t.HasCheckConstraint("CK_tickets_status_range", "\"Status\" BETWEEN 1 AND 6");
            t.HasCheckConstraint("CK_tickets_priority_range", "\"Priority\" BETWEEN 1 AND 4");
            t.HasCheckConstraint("CK_tickets_folio_not_blank", "btrim(\"Folio\") <> ''");
            t.HasCheckConstraint("CK_tickets_title_not_blank", "btrim(\"Title\") <> ''");
            t.HasCheckConstraint("CK_tickets_description_not_blank", "btrim(\"Description\") <> ''");
            t.HasCheckConstraint("CK_tickets_sla_accumulated_paused_non_negative", "\"SlaAccumulatedPausedSeconds\" >= 0");
            t.HasCheckConstraint("CK_tickets_sla_paused_only_when_waiting_customer", "\"SlaPausedAtUtc\" IS NULL OR \"Status\" = 4");
        });
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Folio).IsRequired().HasMaxLength(20);
        builder.HasIndex(t => t.Folio).IsUnique();

        builder.Property(t => t.Title).IsRequired().HasMaxLength(200);
        builder.Property(t => t.Description).IsRequired().HasMaxLength(4000);
        builder.Property(t => t.Status).IsRequired();
        builder.Property(t => t.Priority).IsRequired();
        builder.Property(t => t.CreatedAtUtc).IsRequired();
        builder.Property(t => t.SlaAccumulatedPausedSeconds).IsRequired().HasDefaultValue(0L);
        builder.Property(t => t.SlaWarningSentAtUtc).HasColumnType("timestamp with time zone");
        builder.Property(t => t.SlaBreachedAtUtc).HasColumnType("timestamp with time zone");
        builder.Property(t => t.IsSlaBreached).IsRequired().HasDefaultValue(false);

        // Concurrencia optimista con la columna de sistema xmin en PostgreSQL
        builder.Property(t => t.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne(t => t.Category)
            .WithMany(c => c.Tickets)
            .HasForeignKey(t => t.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.Requester)
            .WithMany(u => u.CreatedTickets)
            .HasForeignKey(t => t.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.AssignedAgent)
            .WithMany(u => u.AssignedTickets)
            .HasForeignKey(t => t.AssignedAgentId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(t => t.Status);
        builder.HasIndex(t => t.Priority);
        builder.HasIndex(t => t.SlaDueAtUtc);
        builder.HasIndex(t => t.CreatedAtUtc);
        builder.HasIndex(t => new { t.Status, t.CreatedAtUtc });
        builder.HasIndex(t => new { t.AssignedAgentId, t.Status });
        builder.HasIndex(t => new { t.Status, t.SlaDueAtUtc })
            .HasDatabaseName("IX_tickets_sla_monitor_active")
            .HasFilter("\"Status\" IN (1, 2, 3) AND \"SlaPausedAtUtc\" IS NULL AND \"SlaDueAtUtc\" IS NOT NULL AND (\"IsSlaBreached\" = false OR \"SlaWarningSentAtUtc\" IS NULL)");
    }
}
