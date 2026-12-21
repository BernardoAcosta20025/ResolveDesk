using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketHistoryConfiguration : IEntityTypeConfiguration<TicketHistory>
{
    public void Configure(EntityTypeBuilder<TicketHistory> builder)
    {
        builder.ToTable("ticket_history", t =>
        {
            t.HasCheckConstraint("CK_ticket_history_field_name_not_blank", "btrim(\"FieldName\") <> ''");
        });
        builder.HasKey(th => th.Id);

        builder.Property(th => th.FieldName).IsRequired().HasMaxLength(100);
        builder.Property(th => th.OldValue).HasMaxLength(500);
        builder.Property(th => th.NewValue).HasMaxLength(500);
        builder.Property(th => th.ChangedAtUtc).IsRequired();

        builder.HasOne(th => th.Ticket)
            .WithMany(t => t.History)
            .HasForeignKey(th => th.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(th => th.ChangedBy)
            .WithMany()
            .HasForeignKey(th => th.ChangedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(th => new { th.TicketId, th.ChangedAtUtc });
    }
}
