using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ThemeEntite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Theme",
                schema: "facturation",
                table: "entites",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "ocean");

            // Couleur de départ de chaque société existante (décidé le 2026-12-14) : Océan pour Africa PT / MK4, Bordeaux pour BECOMAR.
            migrationBuilder.Sql("UPDATE facturation.entites SET \"Theme\" = 'bordeaux' WHERE \"Code\" = 'BBR';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Theme",
                schema: "facturation",
                table: "entites");
        }
    }
}
