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

            // Couleur de départ de chaque société : Océan pour Africa PT / MK4, Graphite pour BECOMAR. Elle se change dans la fiche de la société.
            migrationBuilder.Sql("UPDATE facturation.entites SET \"Theme\" = 'graphite' WHERE \"Code\" = 'BBR';");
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
