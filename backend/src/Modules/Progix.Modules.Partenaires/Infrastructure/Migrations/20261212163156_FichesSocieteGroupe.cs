using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Partenaires.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FichesSocieteGroupe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EntiteGroupe",
                schema: "partenaires",
                table: "partenaires",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_partenaires_EntiteGroupe",
                schema: "partenaires",
                table: "partenaires",
                column: "EntiteGroupe",
                unique: true,
                filter: "\"EntiteGroupe\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_partenaires_EntiteGroupe",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "EntiteGroupe",
                schema: "partenaires",
                table: "partenaires");
        }
    }
}
