using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Infrastructure.Persistence.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketFolioCounterConfiguration : IEntityTypeConfiguration<TicketFolioCounter>
{
    public void Configure(EntityTypeBuilder<TicketFolioCounter> builder)
    {
        builder.ToTable("ticket_folio_counters", t =>
        {
            t.HasCheckConstraint("CK_ticket_folio_counters_year_range", "\"Year\" >= 2000 AND \"Year\" <= 9999");
            t.HasCheckConstraint("CK_ticket_folio_counters_last_sequence_non_negative", "\"LastSequence\" >= 0");
        });

        builder.HasKey(c => c.Year);
        builder.Property(c => c.Year).ValueGeneratedNever();
        builder.Property(c => c.LastSequence).IsRequired();
    }
}
