using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAttachment>
{
    public void Configure(EntityTypeBuilder<TicketAttachment> builder)
    {
        builder.ToTable("ticket_attachments", t =>
        {
            t.HasCheckConstraint("CK_ticket_attachments_file_name_not_blank", "btrim(\"FileName\") <> ''");
            t.HasCheckConstraint("CK_ticket_attachments_content_type_not_blank", "btrim(\"ContentType\") <> ''");
            t.HasCheckConstraint("CK_ticket_attachments_storage_path_not_blank", "btrim(\"StoragePath\") <> ''");
            t.HasCheckConstraint("CK_ticket_attachments_size_bytes_range", "\"SizeBytes\" > 0 AND \"SizeBytes\" <= 5242880");
        });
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

        builder.HasIndex(ta => new { ta.TicketId, ta.UploadedAtUtc })
            .HasDatabaseName("IX_ticket_attachments_TicketId_UploadedAtUtc");

        builder.HasIndex(ta => ta.StoragePath)
            .IsUnique()
            .HasDatabaseName("IX_ticket_attachments_StoragePath");
    }
}
