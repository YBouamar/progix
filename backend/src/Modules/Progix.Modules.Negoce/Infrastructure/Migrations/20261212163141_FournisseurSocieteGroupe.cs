using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FournisseurSocieteGroupe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EntiteGroupe",
                schema: "negoce",
                table: "fournisseurs",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_fournisseurs_EntiteGroupe",
                schema: "negoce",
                table: "fournisseurs",
                column: "EntiteGroupe",
                unique: true,
                filter: "\"EntiteGroupe\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fournisseurs_EntiteGroupe",
                schema: "negoce",
                table: "fournisseurs");

            migrationBuilder.DropColumn(
                name: "EntiteGroupe",
                schema: "negoce",
                table: "fournisseurs");
        }
    }
}
