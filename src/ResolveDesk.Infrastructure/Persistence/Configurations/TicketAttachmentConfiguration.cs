using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAttachment>
{
    public void Configure(EntityTypeBuilder<TicketAttachment> builder)
    {
        builder.ToTable("ticket_attachments");
        builder.HasKey(ta => ta.Id);

        builder.Property(ta => ta.FileName).IsRequired().HasMaxLength(255);
        builder.Property(ta => ta.ContentType).IsRequired().HasMaxLength(100);
        builder.Property(ta => ta.SizeBytes).IsRequired();
        builder.Property(ta => ta.StoragePath).IsRequired().HasMaxLength(500);
        builder.Property(ta => ta.UploadedAtUtc).IsRequired();

        builder.HasOne(ta => ta.Ticket)
            .WithMany(t => t.Attachments)
            .HasForeignKey(ta => ta.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(ta => ta.UploadedBy)
            .WithMany()
            .HasForeignKey(ta => ta.UploadedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
