using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Commercial.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CodeDemandeDevisParSociete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_demandes_devis_Code",
                schema: "commercial",
                table: "demandes_devis");

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_Entite_Code",
                schema: "commercial",
                table: "demandes_devis",
                columns: new[] { "Entite", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_demandes_devis_Entite_Code",
                schema: "commercial",
                table: "demandes_devis");

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_Code",
                schema: "commercial",
                table: "demandes_devis",
                column: "Code",
                unique: true);
        }
    }
}
