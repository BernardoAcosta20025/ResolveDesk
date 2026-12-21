using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResolveDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TicketsSchemaHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tickets_AssignedAgentId",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_ticket_history_TicketId",
                table: "ticket_history");

            migrationBuilder.CreateTable(
                name: "ticket_folio_counters",
                columns: table => new
                {
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastSequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_folio_counters", x => x.Year);
                    table.CheckConstraint("CK_ticket_folio_counters_last_sequence_non_negative", "\"LastSequence\" >= 0");
                    table.CheckConstraint("CK_ticket_folio_counters_year_range", "\"Year\" >= 2000 AND \"Year\" <= 9999");
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_AssignedAgentId_Status",
                table: "tickets",
                columns: new[] { "AssignedAgentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_CreatedAtUtc",
                table: "tickets",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_tickets_Status_CreatedAtUtc",
                table: "tickets",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_description_not_blank",
                table: "tickets",
                sql: "btrim(\"Description\") <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_folio_not_blank",
                table: "tickets",
                sql: "btrim(\"Folio\") <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_priority_range",
                table: "tickets",
                sql: "\"Priority\" BETWEEN 1 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_status_range",
                table: "tickets",
                sql: "\"Status\" BETWEEN 1 AND 6");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_title_not_blank",
                table: "tickets",
                sql: "btrim(\"Title\") <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_history_TicketId_ChangedAtUtc",
                table: "ticket_history",
                columns: new[] { "TicketId", "ChangedAtUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ticket_history_field_name_not_blank",
                table: "ticket_history",
                sql: "btrim(\"FieldName\") <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_folio_counters");

            migrationBuilder.DropIndex(
                name: "IX_tickets_AssignedAgentId_Status",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_CreatedAtUtc",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_Status_CreatedAtUtc",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_description_not_blank",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_folio_not_blank",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_priority_range",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_status_range",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_title_not_blank",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_ticket_history_TicketId_ChangedAtUtc",
                table: "ticket_history");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ticket_history_field_name_not_blank",
                table: "ticket_history");

            migrationBuilder.CreateIndex(
                name: "IX_tickets_AssignedAgentId",
                table: "tickets",
                column: "AssignedAgentId");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_history_TicketId",
                table: "ticket_history",
                column: "TicketId");
        }
    }
}
