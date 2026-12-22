using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResolveDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommentsAttachmentsSchemaHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_comments_TicketId",
                table: "ticket_comments");

            migrationBuilder.DropIndex(
                name: "IX_ticket_attachments_TicketId",
                table: "ticket_attachments");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_comments_TicketId_CreatedAtUtc",
                table: "ticket_comments",
                columns: new[] { "TicketId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_comments_TicketId_IsInternalNote_CreatedAtUtc",
                table: "ticket_comments",
                columns: new[] { "TicketId", "IsInternalNote", "CreatedAtUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_comments_body_not_blank",
                table: "ticket_comments",
                sql: "btrim(\"Body\") <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_attachments_StoragePath",
                table: "ticket_attachments",
                column: "StoragePath",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_attachments_TicketId_UploadedAtUtc",
                table: "ticket_attachments",
                columns: new[] { "TicketId", "UploadedAtUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_attachments_content_type_not_blank",
                table: "ticket_attachments",
                sql: "btrim(\"ContentType\") <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_attachments_file_name_not_blank",
                table: "ticket_attachments",
                sql: "btrim(\"FileName\") <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_attachments_size_bytes_range",
                table: "ticket_attachments",
                sql: "\"SizeBytes\" > 0 AND \"SizeBytes\" <= 5242880");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_attachments_storage_path_not_blank",
                table: "ticket_attachments",
                sql: "btrim(\"StoragePath\") <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_comments_TicketId_CreatedAtUtc",
                table: "ticket_comments");

            migrationBuilder.DropIndex(
                name: "IX_ticket_comments_TicketId_IsInternalNote_CreatedAtUtc",
                table: "ticket_comments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_comments_body_not_blank",
                table: "ticket_comments");

            migrationBuilder.DropIndex(
                name: "IX_ticket_attachments_StoragePath",
                table: "ticket_attachments");

            migrationBuilder.DropIndex(
                name: "IX_ticket_attachments_TicketId_UploadedAtUtc",
                table: "ticket_attachments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_attachments_content_type_not_blank",
                table: "ticket_attachments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_attachments_file_name_not_blank",
                table: "ticket_attachments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_attachments_size_bytes_range",
                table: "ticket_attachments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_attachments_storage_path_not_blank",
                table: "ticket_attachments");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_comments_TicketId",
                table: "ticket_comments",
                column: "TicketId");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_attachments_TicketId",
                table: "ticket_attachments",
                column: "TicketId");
        }
    }
}
