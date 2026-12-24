using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECDMS.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueApiKeyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_users_api_key",
                table: "users",
                column: "api_key",
                unique: true,
                filter: "api_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_api_key",
                table: "users");
        }
    }
}
