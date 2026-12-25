using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResolveDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SlaMonitoringSchemaHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "SlaAccumulatedPausedSeconds",
                table: "tickets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "SlaBreachedAtUtc",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SlaWarningSentAtUtc",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tickets_sla_monitor_active",
                table: "tickets",
                columns: new[] { "Status", "SlaDueAtUtc" },
                filter: "\"Status\" IN (1, 2, 3) AND \"SlaPausedAtUtc\" IS NULL AND \"SlaDueAtUtc\" IS NOT NULL AND (\"IsSlaBreached\" = false OR \"SlaWarningSentAtUtc\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_sla_accumulated_paused_non_negative",
                table: "tickets",
                sql: "\"SlaAccumulatedPausedSeconds\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_tickets_sla_paused_only_when_waiting_customer",
                table: "tickets",
                sql: "\"SlaPausedAtUtc\" IS NULL OR \"Status\" = 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tickets_sla_monitor_active",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_sla_accumulated_paused_non_negative",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_tickets_sla_paused_only_when_waiting_customer",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "SlaAccumulatedPausedSeconds",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "SlaBreachedAtUtc",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "SlaWarningSentAtUtc",
                table: "tickets");
        }
    }
}
