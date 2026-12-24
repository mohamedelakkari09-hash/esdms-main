using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECDMS.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddApiKeyToUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "api_key",
                table: "users",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "api_key",
                table: "users");
        }
    }
}
