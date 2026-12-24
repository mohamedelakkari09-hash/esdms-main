using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V2Phase1AssetLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "acquisition_date",
                table: "resources",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_dedicated_to_disaster",
                table: "resources",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "owning_department",
                table: "resources",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "useful_life_years",
                table: "resources",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "wear_condition",
                table: "resources",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "allocation_context",
                table: "resource_allocations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "inspection_team_id",
                table: "damage_assessments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "asset_maintenances",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maintenance_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    maintenance_type = table.Column<string>(type: "text", nullable: false),
                    cost = table.Column<decimal>(type: "numeric", nullable: false),
                    duration_days = table.Column<int>(type: "integer", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    performed_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_maintenances", x => x.id);
                    table.ForeignKey(
                        name: "fk_asset_maintenances_resources_resource_id",
                        column: x => x.resource_id,
                        principalTable: "resources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_damage_assessments_inspection_team_id",
                table: "damage_assessments",
                column: "inspection_team_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_maintenances_resource_id",
                table: "asset_maintenances",
                column: "resource_id");

            migrationBuilder.AddForeignKey(
                name: "fk_damage_assessments_teams_inspection_team_id",
                table: "damage_assessments",
                column: "inspection_team_id",
                principalTable: "teams",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_damage_assessments_teams_inspection_team_id",
                table: "damage_assessments");

            migrationBuilder.DropTable(
                name: "asset_maintenances");

            migrationBuilder.DropIndex(
                name: "ix_damage_assessments_inspection_team_id",
                table: "damage_assessments");

            migrationBuilder.DropColumn(
                name: "acquisition_date",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "is_dedicated_to_disaster",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "owning_department",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "useful_life_years",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "wear_condition",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "allocation_context",
                table: "resource_allocations");

            migrationBuilder.DropColumn(
                name: "inspection_team_id",
                table: "damage_assessments");
        }
    }
}
