using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class TicketCommentConfiguration : IEntityTypeConfiguration<TicketComment>
{
    public void Configure(EntityTypeBuilder<TicketComment> builder)
    {
        builder.ToTable("ticket_comments", t =>
        {
            t.HasCheckConstraint("CK_ticket_comments_body_not_blank", "btrim(\"Body\") <> ''");
        });
        builder.HasKey(tc => tc.Id);

        builder.Property(tc => tc.Body).IsRequired().HasMaxLength(3000);
        builder.Property(tc => tc.IsInternalNote).IsRequired().HasDefaultValue(false);
        builder.Property(tc => tc.CreatedAtUtc).IsRequired();

        builder.HasOne(tc => tc.Ticket)
            .WithMany(t => t.Comments)
            .HasForeignKey(tc => tc.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(tc => tc.Author)
            .WithMany()
            .HasForeignKey(tc => tc.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(tc => new { tc.TicketId, tc.CreatedAtUtc })
            .HasDatabaseName("IX_ticket_comments_TicketId_CreatedAtUtc");

        builder.HasIndex(tc => new { tc.TicketId, tc.IsInternalNote, tc.CreatedAtUtc })
            .HasDatabaseName("IX_ticket_comments_TicketId_IsInternalNote_CreatedAtUtc");
    }
}
