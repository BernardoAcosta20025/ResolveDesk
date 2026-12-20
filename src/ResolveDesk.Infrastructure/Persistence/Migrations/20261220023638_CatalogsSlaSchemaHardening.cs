using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResolveDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatalogsSlaSchemaHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_categories_Name",
                table: "categories");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "categories",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                computedColumnSql: "lower(btrim(\"Name\"))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_Role_IsActive",
                table: "users",
                columns: new[] { "Role", "IsActive" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_sla_policies_first_response_positive",
                table: "sla_policies",
                sql: "\"FirstResponseMinutes\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_sla_policies_resolution_gte_first_response",
                table: "sla_policies",
                sql: "\"ResolutionMinutes\" >= \"FirstResponseMinutes\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_sla_policies_resolution_positive",
                table: "sla_policies",
                sql: "\"ResolutionMinutes\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_categories_NormalizedName",
                table: "categories",
                column: "NormalizedName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_users_Role_IsActive",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_sla_policies_first_response_positive",
                table: "sla_policies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_sla_policies_resolution_gte_first_response",
                table: "sla_policies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_sla_policies_resolution_positive",
                table: "sla_policies");

            migrationBuilder.DropIndex(
                name: "IX_categories_NormalizedName",
                table: "categories");

            migrationBuilder.DropColumn(
                name: "NormalizedName",
                table: "categories");

            migrationBuilder.CreateIndex(
                name: "IX_categories_Name",
                table: "categories",
                column: "Name",
                unique: true);
        }
    }
}
