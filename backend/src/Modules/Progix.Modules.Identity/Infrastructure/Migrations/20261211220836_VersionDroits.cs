using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VersionDroits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VersionDroits",
                schema: "identity",
                table: "roles",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VersionDroits",
                schema: "identity",
                table: "roles");
        }
    }
}
