using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("sla_policies", t =>
        {
            t.HasCheckConstraint("CK_sla_policies_first_response_positive", "\"FirstResponseMinutes\" > 0");
            t.HasCheckConstraint("CK_sla_policies_resolution_positive", "\"ResolutionMinutes\" > 0");
            t.HasCheckConstraint("CK_sla_policies_resolution_gte_first_response", "\"ResolutionMinutes\" >= \"FirstResponseMinutes\"");
        });
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Priority).IsRequired();
        builder.HasIndex(s => s.Priority).IsUnique();
        builder.Property(s => s.FirstResponseMinutes).IsRequired();
        builder.Property(s => s.ResolutionMinutes).IsRequired();
        builder.Property(s => s.IsActive).IsRequired();

        builder.HasData(
            new SlaPolicy { Id = 1, Priority = TicketPriority.Baja, FirstResponseMinutes = 240, ResolutionMinutes = 2880, IsActive = true },
            new SlaPolicy { Id = 2, Priority = TicketPriority.Media, FirstResponseMinutes = 120, ResolutionMinutes = 1440, IsActive = true },
            new SlaPolicy { Id = 3, Priority = TicketPriority.Alta, FirstResponseMinutes = 30, ResolutionMinutes = 480, IsActive = true },
            new SlaPolicy { Id = 4, Priority = TicketPriority.Critica, FirstResponseMinutes = 15, ResolutionMinutes = 120, IsActive = true }
        );
    }
}
