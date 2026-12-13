using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Commercial.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NomsValidateursEtDoublonProspect : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fiches_CleDoublon",
                schema: "commercial",
                table: "fiches");

            migrationBuilder.AddColumn<string>(
                name: "RevueParNom",
                schema: "commercial",
                table: "ouvertures_compte",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SaisieParNom",
                schema: "commercial",
                table: "ouvertures_compte",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidationParNom",
                schema: "commercial",
                table: "ouvertures_compte",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AvisDCParNom",
                schema: "commercial",
                table: "demandes_plafond",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecisionParNom",
                schema: "commercial",
                table: "demandes_plafond",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            // Prospects déjà en double (créations simultanées d'avant l'index) : le plus récent reçoit une clé distincte, nom inchangé,
            // pour que l'index unique se crée ; le doublon reste visible et se réunit à la main.
            migrationBuilder.Sql("""
                UPDATE commercial.fiches f SET "CleDoublon" = left(f."CleDoublon", 190) || ' #' || left(f."Id"::text, 8)
                WHERE f."PartenaireId" IS NULL AND EXISTS (
                    SELECT 1 FROM commercial.fiches g
                    WHERE g."PartenaireId" IS NULL AND g."CleDoublon" = f."CleDoublon"
                      AND (g."CreatedAt" < f."CreatedAt" OR (g."CreatedAt" = f."CreatedAt" AND g."Id" < f."Id")));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_fiches_CleDoublon",
                schema: "commercial",
                table: "fiches",
                column: "CleDoublon",
                unique: true,
                filter: "\"PartenaireId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fiches_CleDoublon",
                schema: "commercial",
                table: "fiches");

            migrationBuilder.DropColumn(
                name: "RevueParNom",
                schema: "commercial",
                table: "ouvertures_compte");

            migrationBuilder.DropColumn(
                name: "SaisieParNom",
                schema: "commercial",
                table: "ouvertures_compte");

            migrationBuilder.DropColumn(
                name: "ValidationParNom",
                schema: "commercial",
                table: "ouvertures_compte");

            migrationBuilder.DropColumn(
                name: "AvisDCParNom",
                schema: "commercial",
                table: "demandes_plafond");

            migrationBuilder.DropColumn(
                name: "DecisionParNom",
                schema: "commercial",
                table: "demandes_plafond");

            migrationBuilder.CreateIndex(
                name: "IX_fiches_CleDoublon",
                schema: "commercial",
                table: "fiches",
                column: "CleDoublon");
        }
    }
}
